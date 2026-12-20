# Interpreters

A collection of language-processing projects for a simple imperative language, covering direct AST interpretation, stack-machine execution, and compilation to stack-machine instructions.

## Projects

- [Interpreter](./Interpreter) — .NET interpreter for a simple imperative language that executes programs represented as a JSON AST.
- [StackMachine](./StackMachine) — .NET interpreter for an abstract stack machine that executes programs represented as JSON instruction sequences.
- [Compiler](./Compiler) — A Go compiler that parses source programs, generates JSON instructions for the stack machine, and executes them using a built-in virtual machine.

The two C# executors share [Language.Runtime](./Shared): values, signed 32-bit
arithmetic, structured input, comparison, and output formatting. Supported
values include integers, mutable UTF-8 strings, fixed-size arrays,
S-expressions, and lists.

## Build

C# projects target `net10.0` and require a compatible .NET SDK. The compiler
requires Go 1.18 or later. CLI regression and integration tests additionally
require Python 3.9 or later without extra packages.

From the repository root:

```sh
dotnet build Interpreter.slnx
```

From `Compiler/`:

```sh
go build -o ../artifacts/smcompiler .
```

On Windows, use `smcompiler.exe` as the output file name.
`Interpreter.slnx` contains all C# libraries, executables, and the test project.
The Go compiler is built separately.

## Execution pipeline

The [C# Interpreter](./Interpreter) executes an abstract syntax tree (AST)
provided as JSON. The [Go compiler](./Compiler) parses source text into an
AST and translates it into stack-machine instructions.

```mermaid
flowchart TD
    ast[JSON AST] --> interpreter["C# Interpreter"]
    source[Source text] --> parser[Go lexer and parser]
    parser --> tree[Go AST] --> compiler[Go compiler]
    compiler --> code[Stack-machine instructions]
    code -->|In memory| vm[Go VM]
    code -->|Export| json[JSON instructions] --> machine["C# StackMachine"]
    code -->|"--asm"| asm["ARM64 assembly (.s)"]
    asm --> clang[Clang and linker]
    runtime["C runtime (runtime.c)"] --> clang
    clang --> native[macOS ARM64 executable]
```

### Run the same program on both virtual machines

By default, the compiler writes JSON instructions and runs the in-memory
instructions on the Go VM. The [C# StackMachine](./StackMachine) reads the
generated JSON file. Use `--compile-only` to skip the Go VM.

Run these commands from the repository root after building. Both machines
print `42, 3` for [native.txt](./Compiler/examples/native.txt) with input
`3, 4`. The program computes `(3 + 4) * 6` and counts the UTF-8 bytes in `"Я!"`.

```sh
artifacts/smcompiler --output artifacts/native.json --input Compiler/examples/native.input Compiler/examples/native.txt
dotnet run --project StackMachine/src/StackMachine.Cli -- artifacts/native.json Compiler/examples/native.input
```

Both VMs support local scopes and recursive functions. The
[functions example](./Compiler/examples/functions.txt) demonstrates both.

Both C# CLIs accept `<program.json> [input.txt]`. If the input file is omitted,
they read stdin until EOF. Input values use commas and JSON string escapes.
Output values use `, ` and a final newline. A program without writes produces
empty stdout. Runtime or formatting errors discard pending output.

### Build a native executable for macOS ARM64

`--asm` translates the same instructions directly into assembly without
running either VM. The [C runtime](./Compiler/runtime/runtime.c) handles
integer I/O, string allocation and byte length.

Generate the assembly on any supported host. Run the last two commands on
an Apple Silicon Mac with Clang installed. The executable prints `42, 3`.

```sh
artifacts/smcompiler --asm --output artifacts/native.s Compiler/examples/native.txt
clang -arch arm64 -std=c11 artifacts/native.s Compiler/runtime/runtime.c -o artifacts/native
./artifacts/native < Compiler/examples/native.input
```

The [native backend](./Compiler/README.md#macos-arm64-and-the-c-runtime)
supports straight-line programs with local variables, integer `+`, `-` and `*`,
integer I/O, string literals and string length. Use a VM for branches, loops,
arrays and user-defined functions.

## Verification

Run from the repository root after building:

```sh
dotnet test Shared/tests/Language.Runtime.Tests/Language.Runtime.Tests.csproj --no-build
python Interpreter/tests/regression.py --no-build
python StackMachine/tests/regression.py --no-build
python tests/integration.py --no-build
```

Also run `go test ./...`, `go vet ./...`, and `gofmt -l .` from `Compiler/`.
The formatting command should produce no output.

The integration runner builds a temporary Go executable, compiles source
programs, and compares Go VM output with the C# machine running the emitted
JSON. For examples with a matching JSON AST, it also checks the C# interpreter.
The tests run offline.
Use `--go`, `--dotnet`, or `--compiler` to select alternative executables.

Depth limits are documented in each project's README. Go and C# use different
controlled nesting limits; cycles and excessive depth produce diagnostics.

## Continuous integration

[GitHub Actions](./.github/workflows/ci.yml) runs on pull requests, pushes to
`main` and manual dispatches:

- C# builds, unit tests, and CLI regressions on Linux and Windows.
- C# formatting verification on Linux.
- Go formatting, build, vet, and tests on Linux.
- Cross-language integration tests on Linux after the C# and Go checks pass.

`global.json` keeps SDK selection within stable .NET 10 feature bands, including
when newer or preview SDKs are installed. CI uses Python 3.12 and the current
stable Go toolchain; the Go language version remains defined in `Compiler/go.mod`.

To enforce CI before merging, configure the repository's `main` ruleset to
require `C# (ubuntu-latest)`, `C# (windows-latest)`, `Go`, and `Integration` after
their first successful run. Adding a workflow does not itself prevent merges.
