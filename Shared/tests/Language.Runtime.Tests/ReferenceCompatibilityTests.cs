using Interpreter.Ast.Serialization;
using Interpreter.Ast.Statements;
using Interpreter.Runtime;
using Language.Runtime.Exceptions;
using Language.Runtime.Formatting;
using Language.Runtime.Input;
using Language.Runtime.Values;
using StackMachine.Core.Execution;
using StackMachine.Core.Instructions;
using StackMachine.Core.Serialization;
using System.Text.Json;
using Xunit;

namespace Language.Runtime.Tests;

public sealed class ReferenceCompatibilityTests
{
    public static IEnumerable<object[]> Cases()
    {
        foreach (string fixture in new[] { "reference.json", "switch.json", "scopes.json" })
        {
            using JsonDocument document = ReadFixture(fixture);

            foreach (JsonElement item in document.RootElement.GetProperty("cases").EnumerateArray())
            {
                string name = item.GetProperty("name").GetString() ?? throw new InvalidDataException("Missing fixture name");
                yield return new object[] { fixture, name, "ast" };

                if (item.TryGetProperty("sm", out _))
                {
                    yield return new object[] { fixture, name, "sm" };
                }
            }
        }
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void ExecutionMatchesReference(string file, string name, string executor)
    {
        using JsonDocument document = ReadFixture(file);
        JsonElement fixture = document.RootElement.GetProperty("cases").EnumerateArray()
            .First(item => item.GetProperty("name").GetString() == name);
        JsonElement expected = fixture.GetProperty(executor);
        string input = fixture.GetProperty("input").GetString() ?? string.Empty;
        string json = expected.GetProperty("json").GetString() ?? string.Empty;
        string output = expected.GetProperty("output").GetString() ?? string.Empty;
        bool fails = !string.IsNullOrEmpty(expected.GetProperty("error").GetString());

        if (executor == "ast")
        {
            Statement program = AstJsonParser.Parse(json);
            using var source = new StringReader(input);
            using var destination = new StringWriter();
            var engine = new InterpreterEngine(source, destination);

            if (fails)
            {
                Assert.ThrowsAny<LanguageRuntimeException>(() => engine.Execute(program));
                Assert.Empty(destination.ToString());
            }
            else
            {
                engine.Execute(program);
                Assert.Equal(output.Length == 0 ? string.Empty : output + Environment.NewLine, destination.ToString());
            }
        }
        else
        {
            IReadOnlyList<Instruction> program = MachineProgramJsonParser.Parse(json);
            IReadOnlyList<RuntimeValue> values = ValueInputReader.Parse(input);
            var engine = new StackMachineEngine();

            if (fails)
            {
                Assert.ThrowsAny<LanguageRuntimeException>(() => engine.Execute(program, values));
            }
            else
            {
                Assert.Equal(output, RuntimeValueFormatter.FormatOutput(engine.Execute(program, values)));
            }
        }
    }

    private static JsonDocument ReadFixture(string file)
    {
        return JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", file)));
    }
}
