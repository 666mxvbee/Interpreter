# Interpreter

A C# interpreter for a small imperative language. It executes a JSON AST produced
by the [reference frontend](https://dboulytchev.github.io/eval.html); it does not
parse source text. Values, input, arithmetic, comparison, and formatting come
from [Language.Runtime](../Shared/README.md), shared with the C# stack machine.

## Build and run

All commands below run from the repository root. The C# projects target
`net10.0`; use a .NET SDK that supports that target.

~~~sh
dotnet build Interpreter.slnx
dotnet run --project Interpreter/src/Interpreter.Cli -- <program.json> [input.txt]
~~~

The optional `input.txt` argument is a file path. Without it, input is read from stdin until
EOF. The entire input is validated before execution, including unused values.
An empty input file is valid when the program does not execute `read`.

~~~sh
dotnet run --project Interpreter/src/Interpreter.Cli -- Interpreter/examples/input/scopes/program.json Interpreter/examples/input/scopes/input.txt
dotnet run --project Interpreter/src/Interpreter.Cli -- Interpreter/examples/input/functions/program.json Interpreter/examples/input/functions/input.txt
dotnet run --project Interpreter/src/Interpreter.Cli -- Interpreter/examples/input/features/program.json Interpreter/examples/input/features/input.txt
dotnet run --project Interpreter/src/Interpreter.Cli -- Interpreter/examples/input/constructors/program.json Interpreter/examples/input/constructors/input.txt
~~~

The constructors example prints:

~~~text
Foo (9, "x"), 2, "x"
~~~

Each example has its executable JSON in `examples/input/<name>/program.json`
and expected output in `examples/output/<name>.txt`. A `program.src` file,
where present, documents the source program; the CLI still consumes JSON.

## AST and execution

`Interpreter.Ast` defines expressions, statements, and a strict JSON parser.
Expressions produce values; statements change variables, mutate values, control
execution, or perform I/O. For example:

~~~json
{"write": {"binop": "+", "left": {"const": 1}, "right": {"const": 2}}}
~~~

| Expression | JSON AST |
| --- | --- |
| Integer | `{"const": 42}` |
| Variable | `{"var": "a"}` |
| String | `{"string": "abc"}` |
| Array | `{"array": [{"const": 1}, {"const": 2}]}` |
| Element | `{"elem": {"var": "a"}, "index": {"const": 0}}` |
| Length | `{"length": {"var": "a"}}` |
| Constructor | `{"sexp": "Cons", "args": [{"const": 1}, {"sexp": "Nil", "args": []}]}` |
| Function call | `{"call": {"fun": "fact", "args": [{"const": 5}]}}` |

Statements include `"skip"`, `seq`, `assn`, `set`, `read`, `write`, `if`,
`while`, `do`, `switch`, `scope`, `call`, and `return`. Element assignment uses:

~~~json
{
  "set": {
    "dst": {"var": "a"},
    "idx": {"const": 0},
    "value": {"const": 9}
  }
}
~~~

The parser checks required properties, property counts, types, identifiers, and
integer ranges. Invalid shapes report a JSON path such as `$.write.args[1]`.
Array literals must be non-empty, matching the source grammar; empty arrays in
input are supported. Constructor argument lists may be empty.

`Interpreter.Runtime` evaluates the parsed objects using explicit work stacks.
Inside explicit scopes and function calls, binary operands evaluate left to
right. Element access evaluates the source before the index. Element assignment
evaluates the destination, index, and value in that order before checking the
index type and bounds. Outside those scopes, the earlier AST order still applies.
Binary expressions start with the right operand, element access starts with the
index, and element assignment evaluates the value, index, and destination.

## Local variable declarations

A `scope` node lists its declarations in `decls` and stores the
executable statements in `body`. For example, this AST declares `x` and
prints its initial value, `0`.

~~~json
{
  "scope": {
    "decls": [{"name": "x", "spec": "var"}],
    "body": {"write": {"var": "x"}}
  }
}
~~~

Each entry to a scope creates fresh bindings. Variables start at `0`. The
reference frontend puts explicit initializers in `body` as assignment statements. The
interpreter runs those assignments in the order given by the AST. Repeated
declarations of the same name in one scope share a binding.

Reads and assignments find the nearest binding, including variables introduced
by a matching `case`. A block can shadow an outer binding. Its local names
go out of scope when the block finishes. Within an active `scope`, assignment
and `read` require an existing binding. Outside explicit scopes, either can
still create a global variable as in earlier AST programs. Both forms use the
same CLI command.

The current reference requires declarations even for an exported AST without
a `scope` node. Such an export can be identical to an earlier AST that creates
variables implicitly. To require declarations for a whole AST body, put it in
a `scope` node and list the declared names in `decls`.

The `scopes` example is exported from this source and prints `5, 100`.

~~~text
{
    var x = 100, y = 3;
    {
        var x = 2;
        write(x + y);
    }
    write(x);
}
~~~

## Functions

Declare a function with `fun`. The `functions` example prints `120`.

~~~text
{
    fun fact(n) {
        if (n <= 1) {
            return 1;
        } else {
            return n * fact(n - 1);
        }
    }
    write(fact(5));
}
~~~

A function declaration appears in `scope.decls`. Its `spec` contains
`{"fun": {"args": ["n"], "body": ...}}` with the parameter names and the body
statement. The interpreter installs all declarations before running the
scope body, so functions can call themselves and one another.

The same `call` node works as an expression or a statement. The interpreter
resolves the name and checks the argument count before evaluating the arguments
from left to right. Each call creates fresh parameter bindings. Name lookup uses
the scopes active at the time of the call, including the caller's local bindings.
Functions can be assigned to variables, passed as arguments, and returned. A
later assignment to a name that already holds a function raises a runtime error.

`return expr;` records a result in the active call and execution continues
through the body. `return;` is a no-op. A call starts with result `0`, and a
call statement discards the result when the body finishes. In JSON, these two
return forms are `{"return": {"expr": ...}}` and `{"return": ""}`.

## Switch and pattern matching

~~~text
{
    switch (100) {
        case x ->
            switch (Pair(1, 2)) {
                case Pair(x, y) -> write(x + y);
                | case _ -> write(0);
            }
            write(x);
    }
}
~~~

Expected output is `3, 100`. Obtain executable JSON AST from
the [reference frontend](https://dboulytchev.github.io/eval.html), then pass it
to the interpreter CLI as usual. Source text is not accepted by this CLI.

A standalone switch statement has this JSON shape:

~~~json
{
  "switch": {
    "scrutinee": {"sexp": "Pair", "args": [{"const": 1}, {"const": 2}]},
    "branches": [
      {
        "pattern": {
          "sexp": "Pair",
          "args": [
            {"bind": {"name": "x", "pattern": {"wildcard": []}}},
            {"bind": {"name": "y", "pattern": {"wildcard": []}}}
          ]
        },
        "branch": {"write": {"binop": "+", "left": {"var": "x"}, "right": {"var": "y"}}}
      },
      {"pattern": {"wildcard": []}, "branch": {"write": {"const": 0}}}
    ]
  }
}
~~~

This standalone JSON prints `3`. It represents the inner switch from the
source example. Patterns have their own AST node types:

| Source pattern | JSON pattern |
| --- | --- |
| `_` | `{"wildcard": []}` |
| `x` | `{"bind": {"name": "x", "pattern": {"wildcard": []}}}` |
| `x @ #int` | `{"bind": {"name": "x", "pattern": "#int"}}` |
| `42` or a character with code 42 | `42` |
| `"hello"` | `"hello"` |
| `[_, _]` | `{"array": [{"wildcard": []}, {"wildcard": []}]}` |
| `Pair(_, _)` | `{"sexp": "Pair", "args": [{"wildcard": []}, {"wildcard": []}]}` |
| `{}` | `{"sexp": "nil", "args": []}` |
| `#int`, `#string`, `#array`, `#sexp` | The corresponding JSON string |

List patterns and `head : tail` use nested `cons`/`nil` S-expression patterns.
Array patterns require an exact length; constructor patterns require an exact
tag and argument count. String literals compare UTF-8 bytes, while character
patterns compare integer codes. The reference parser accepts integer patterns
even though its displayed `patternPrimary` grammar omits `CONST`.

The scrutinee is evaluated once. Branches are tried in source order, and only
the first matching branch executes. No match produces a `match failure on ...`
language error, discarding buffered output. Bindings are collected separately
until a whole pattern succeeds. Repeated names overwrite earlier bindings in
left-to-right matching order; an `x @ pattern` binding is installed after its
inner pattern matches.

`RuntimeState` maintains a stack of dictionaries. Pattern variables belong to
a temporary scope, shadow outer variables, and disappear on leaving the branch.
Nested switches add nested scopes. Assignment and `read` update the nearest
binding. Mutations through bound strings, arrays, and S-expressions remain
visible through their other references. Scope cleanup also runs after
execution errors.

Pattern matching uses an explicit work stack and the existing runtime depth
limit. Pattern JSON uses the existing strict shape validation and JSON depth
limit. The reference JSON format represents both a type pattern and a literal
string equal to `"#int"`, `"#string"`, `"#array"`, or `"#sexp"` identically;
these four JSON strings are interpreted as type patterns because their original
source spelling cannot be recovered from the exported AST.

## Values and operations

- Integers are signed 32-bit values. Addition, subtraction, and multiplication
  wrap on overflow. Division truncates toward zero; remainder has the dividend's
  sign. `-2147483648 / -1` yields `-2147483648`, and its remainder is zero.
  Division or remainder by zero is a language error.
- Zero is false; any other integer is true. `&&` and `!!` (OR) evaluate and
  validate both operands. Logic and comparisons return zero or one.
- Strings are mutable UTF-8 bytes. Length counts bytes: `"Я"` has length two,
  with bytes 208 and 175. Element writes require an integer from 0 to 255.
  Invalid UTF-8 after mutation decodes with replacement characters.
- Arrays have fixed length and heterogeneous elements. Strings, arrays, and
  S-expressions share references on assignment; mutations through aliases are
  visible. Every evaluation of a literal creates a fresh value.
- S-expressions contain a tag and mutable arguments. Length and indexing operate
  on those arguments. `Cons(1, Nil)` is a generic constructor; lists use the
  reserved lowercase `cons` and `nil` tags. The `:` operator constructs a list
  cell; reference-generated JSON can represent it directly as a `cons` node.
- `+` joins two strings or a string and an integer in either order, producing
  a fresh string. For example, `"a" + 2` yields `"a2"`.
- Strings compare by bytes, arrays by length then elements, and S-expressions
  by tag, argument count, then arguments. Different types are unequal even
  inside structures. For example, `1 != "1"` yields `1`. Ordering values of
  different types raises a language error.
- Unknown variables, unsuitable types, invalid indices, and exhausted input
  produce controlled language errors.

## Input and output

Canonical input separates values with commas:

~~~text
42, "abc", [1, []], Cons(1, Nil), {1, 2}, {}
~~~

Input supports JSON string escapes, nested arrays, constructors, lists, and
empty strings/arrays/lists. Whitespace-separated values remain accepted for
legacy integer input files. Numeric literals outside `int32` are rejected.

Successful output joins `write` values with `, ` and adds one final newline.
With no writes, stdout is empty. Strings are quoted, arrays use commas,
constructors print as `Cons (1, Nil)`, and lists as `{1, 2}`.
Characters inside output strings are printed literally, so output is not
necessarily valid JSON.

Writes buffer references until the whole program succeeds. Consequently,
mutating a string or array after a write also changes that earlier write's final
representation. Any execution or formatting error discards all pending output.
Diagnostics go to stderr.

Exit codes: `0` success; `1` invalid file, JSON, AST, input, or execution;
`2` invalid arguments (including `--help`).

## Depth limits and nested sums

JSON AST nesting is limited to 512 JSON containers. Input, expression evaluation,
output, and value comparison use explicit stacks and a nesting limit of 4096.
Long statement sequences execute without recursive calls. At most 256 function
calls can be active at once. Exceeding the limit produces a language error.
Cycles encountered during formatting or structural comparison produce controlled
errors. Repeated references to an acyclic child remain valid.

~~~sh
dotnet run --project Interpreter/src/Interpreter.Cli -- Interpreter/examples/input/nested-sum/program.json Interpreter/examples/input/nested-sum/input.txt
~~~

This example prints `21`. Each data element is either `[0, number]` or
`[1, nested array]`. A loop and explicit stack traverse the structure; tests
include generated trees and 1000 nested levels.

## Tests

Python 3 is needed for CLI regressions; no extra Python packages are required.

~~~sh
dotnet test Shared/tests/Language.Runtime.Tests/Language.Runtime.Tests.csproj
python Interpreter/tests/regression.py --no-build
~~~

Build first when using `--no-build`. Omit it to let the Python runner build the
root solution. The runner obtains the executable path from MSBuild; use
`--dll <path>` for another build output or `--dotnet <path>` for another SDK.

Tests cover CLI behavior, runnable examples, generated nested sums, and shared
runtime operations. Regression cases exercise local scopes, function calls,
switch branches, and implicit global variables. These tests run offline.
