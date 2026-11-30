using Interpreter.Ast.Declarations;
using Interpreter.Ast.Expressions;
using Interpreter.Ast.Statements;
using System.Text.Json;

namespace Interpreter.Ast.Serialization;

public static partial class AstJsonParser
{
    private static FunctionDeclaration ParseFunctionDeclaration(string name, JsonElement element, string path)
    {
        EnsureObjectPropertyCount(element, path, 2);
        JsonElement arguments = GetRequiredProperty(element, "args", path);

        if (arguments.ValueKind != JsonValueKind.Array)
        {
            throw new AstJsonException($"{path}.args: expected an array of parameter names");
        }

        string[] parameters = new string[arguments.GetArrayLength()];
        int index = 0;

        foreach (JsonElement parameter in arguments.EnumerateArray())
        {
            parameters[index] = ParseIdentifier(parameter, $"{path}.args[{index}]");
            index++;
        }

        Statement body = ParseStatement(GetRequiredProperty(element, "body", path), $"{path}.body");
        return new FunctionDeclaration(name, parameters, body);
    }

    private static CallExpression ParseCall(JsonElement element, string path)
    {
        EnsureObjectPropertyCount(element, path, 2);
        return new CallExpression(
            ParseIdentifier(GetRequiredProperty(element, "fun", path), $"{path}.fun"),
            ParseElements(GetRequiredProperty(element, "args", path), $"{path}.args", allowEmpty: true));
    }

    private static ReturnStatement ParseReturn(JsonElement element, string path)
    {
        if (element.ValueKind == JsonValueKind.String && string.IsNullOrEmpty(element.GetString()))
        {
            return new ReturnStatement(null);
        }

        EnsureObjectPropertyCount(element, path, 1);
        return new ReturnStatement(ParseExpression(GetRequiredProperty(element, "expr", path), $"{path}.expr"));
    }
}
