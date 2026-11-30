using Interpreter.Ast.Declarations;
using Interpreter.Ast.Expressions;
using Interpreter.Ast.Serialization;
using Interpreter.Ast.Statements;
using Interpreter.Runtime;
using Interpreter.Runtime.Exceptions;
using Xunit;

namespace Language.Runtime.Tests;

public sealed class FunctionTests
{
    [Theory]
    [InlineData("""{"call":{"fun":"f","args":false}}""", "$.call.args")]
    [InlineData("""{"write":{"call":{"fun":"F","args":[]}}}""", "$.write.call.fun")]
    [InlineData(
        """{"scope":{"decls":[{"name":"f","spec":{"fun":{"args":[0],"body":"skip"}}}],"body":"skip"}}""",
        "$.scope.decls[0].spec.fun.args[0]")]
    [InlineData(
        """{"scope":{"decls":[{"name":"f","spec":{"fun":{"args":[],"body":0}}}],"body":"skip"}}""",
        "$.scope.decls[0].spec.fun.body")]
    [InlineData("""{"return":{"expr":0}}""", "$.return.expr")]
    [InlineData("""{"return":"invalid"}""", "$.return")]
    public void MalformedFunctionSyntaxReportsThePath(string json, string path)
    {
        AstJsonException error = Assert.Throws<AstJsonException>(() => AstJsonParser.Parse(json));
        Assert.Contains(path, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(
        """{"call":{"fun":"missing","args":[{"var":"argument"}]}}""",
        "Variable missing is not defined")]
    [InlineData(
        """{"scope":{"decls":[{"name":"f","spec":"var"}],"body":{"call":{"fun":"f","args":[{"var":"argument"}]}}}}""",
        "Value f is not a function")]
    [InlineData(
        """{"scope":{"decls":[{"name":"f","spec":{"fun":{"args":[],"body":"skip"}}}],"body":{"call":{"fun":"f","args":[{"var":"argument"}]}}}}""",
        "Function f expects 0 arguments but received 1")]
    public void CallValidatesTheTargetAndArityBeforeEvaluatingArguments(string json, string message)
    {
        Statement program = AstJsonParser.Parse(json);
        using var input = new StringReader(string.Empty);
        using var output = new StringWriter();
        var engine = new InterpreterEngine(input, output);

        InterpreterRuntimeException error = Assert.Throws<InterpreterRuntimeException>(() => engine.Execute(program));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
        Assert.Empty(output.ToString());
    }

    [Fact]
    public void ExcessiveRecursionDiscardsCallFramesAndOutput()
    {
        const string json = """
            {
                "scope": {
                    "decls": [
                        {
                            "name": "recurse",
                            "spec": {"fun": {"args": [], "body": {"call": {"fun": "recurse", "args": []}}}}
                        }
                    ],
                    "body": {
                        "seq": {
                            "left": {"write": {"const": 1}},
                            "right": {"call": {"fun": "recurse", "args": []}}
                        }
                    }
                }
            }
            """;
        Statement program = AstJsonParser.Parse(json);
        using var input = new StringReader(string.Empty);
        using var output = new StringWriter();
        var engine = new InterpreterEngine(input, output);

        InterpreterRuntimeException error = Assert.Throws<InterpreterRuntimeException>(() => engine.Execute(program));
        Assert.Contains("Function call depth limit", error.Message, StringComparison.Ordinal);
        Assert.Empty(output.ToString());

        var readName = new WriteStatement(new VariableExpression("recurse"));
        InterpreterRuntimeException missing = Assert.Throws<InterpreterRuntimeException>(() => engine.Execute(readName));
        Assert.Contains("Variable recurse is not defined", missing.Message, StringComparison.Ordinal);
        Assert.Empty(output.ToString());

        engine.Execute(new AssignmentStatement("recurse", new ConstantExpression(7)));
        var readGlobal = new FunctionDeclaration(
            "readglobal",
            Array.Empty<string>(),
            new ReturnStatement(new VariableExpression("recurse")));
        var call = new CallExpression("readglobal", Array.Empty<Expression>());
        engine.Execute(new ScopeStatement(new[] { readGlobal }, new WriteStatement(call)));
        Assert.Equal("7" + Environment.NewLine, output.ToString());
    }
}
