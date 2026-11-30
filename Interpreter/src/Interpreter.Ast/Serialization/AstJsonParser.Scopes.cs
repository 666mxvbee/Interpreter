using Interpreter.Ast.Declarations;
using Interpreter.Ast.Statements;
using System.Text.Json;

namespace Interpreter.Ast.Serialization;

public static partial class AstJsonParser
{
    private static ScopeStatement ParseScope(JsonElement element, string path)
    {
        EnsureObjectPropertyCount(element, path, 2);
        JsonElement declarations = GetRequiredProperty(element, "decls", path);

        if (declarations.ValueKind != JsonValueKind.Array)
        {
            throw new AstJsonException($"{path}.decls: expected an array of declarations");
        }

        var nodes = new Declaration[declarations.GetArrayLength()];
        int index = 0;

        foreach (JsonElement declaration in declarations.EnumerateArray())
        {
            nodes[index] = ParseDeclaration(declaration, $"{path}.decls[{index}]");
            index++;
        }

        Statement body = ParseStatement(GetRequiredProperty(element, "body", path), $"{path}.body");
        return new ScopeStatement(nodes, body);
    }

    private static Declaration ParseDeclaration(JsonElement element, string path)
    {
        EnsureObjectPropertyCount(element, path, 2);
        string name = ParseIdentifier(GetRequiredProperty(element, "name", path), $"{path}.name");
        JsonElement spec = GetRequiredProperty(element, "spec", path);
        string specPath = $"{path}.spec";

        if (spec.ValueKind == JsonValueKind.String && spec.GetString() == "var")
        {
            return new VariableDeclaration(name);
        }

        EnsureObjectPropertyCount(spec, specPath, 1);
        return ParseFunctionDeclaration(name, GetRequiredProperty(spec, "fun", specPath), $"{specPath}.fun");
    }
}
