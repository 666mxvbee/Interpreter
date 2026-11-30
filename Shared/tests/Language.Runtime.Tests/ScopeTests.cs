using Interpreter.Ast.Expressions;
using Interpreter.Ast.Serialization;
using Interpreter.Ast.Statements;
using Interpreter.Runtime;
using Interpreter.Runtime.Exceptions;
using Language.Runtime.Exceptions;
using Xunit;

namespace Language.Runtime.Tests;

public sealed class ScopeTests
{
    [Theory]
    [InlineData("""{"scope":{"decls":{},"body":"skip"}}""", "$.scope.decls")]
    [InlineData("""{"scope":{"decls":[{"name":"A","spec":"var"}],"body":"skip"}}""", "$.scope.decls[0].name")]
    [InlineData("""{"scope":{"decls":[{"name":"x","spec":"other"}],"body":"skip"}}""", "$.scope.decls[0].spec")]
    [InlineData("""{"scope":{"decls":[],"body":42}}""", "$.scope.body")]
    public void MalformedScopeReportsThePath(string json, string path)
    {
        AstJsonException error = Assert.Throws<AstJsonException>(() => AstJsonParser.Parse(json));
        Assert.Contains(path, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void FailureDiscardsTheActiveScopeAndBufferedOutput()
    {
        const string json = """
            {
                "scope": {
                    "decls": [{"name": "local", "spec": "var"}],
                    "body": {
                        "seq": {
                            "left": {"write": {"var": "local"}},
                            "right": {"write": {"binop": "/", "left": {"const": 1}, "right": {"const": 0}}}
                        }
                    }
                }
            }
            """;
        Statement program = AstJsonParser.Parse(json);
        using var input = new StringReader(string.Empty);
        using var output = new StringWriter();
        var engine = new InterpreterEngine(input, output);

        LanguageRuntimeException failure = Assert.ThrowsAny<LanguageRuntimeException>(() => engine.Execute(program));
        Assert.Contains("Division by zero", failure.Message, StringComparison.Ordinal);
        Assert.Empty(output.ToString());

        var readLocal = new WriteStatement(new VariableExpression("local"));
        InterpreterRuntimeException missing = Assert.Throws<InterpreterRuntimeException>(() => engine.Execute(readLocal));
        Assert.Contains("Variable local is not defined", missing.Message, StringComparison.Ordinal);
        Assert.Empty(output.ToString());

        engine.Execute(new AssignmentStatement("local", new ConstantExpression(5)));
        engine.Execute(readLocal);
        Assert.Equal("5" + Environment.NewLine, output.ToString());
    }
}
