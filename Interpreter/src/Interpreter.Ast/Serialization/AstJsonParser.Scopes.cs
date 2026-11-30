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

        string[] names = new string[declarations.GetArrayLength()];
        int index = 0;

        foreach (JsonElement declaration in declarations.EnumerateArray())
        {
            string declarationPath = $"{path}.decls[{index}]";
            EnsureObjectPropertyCount(declaration, declarationPath, 2);
            JsonElement spec = GetRequiredProperty(declaration, "spec", declarationPath);

            if (spec.ValueKind != JsonValueKind.String || spec.GetString() != "var")
            {
                throw new AstJsonException($"{declarationPath}.spec: expected a variable declaration (\"var\")");
            }

            names[index] = ParseIdentifier(
                GetRequiredProperty(declaration, "name", declarationPath), $"{declarationPath}.name");
            index++;
        }

        Statement body = ParseStatement(GetRequiredProperty(element, "body", path), $"{path}.body");
        return new ScopeStatement(names, body);
    }
}
