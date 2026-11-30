using Interpreter.Ast.Declarations;
using Language.Runtime.Values;

namespace Interpreter.Runtime.Values;

internal sealed class FunctionValue : RuntimeValue
{
    public FunctionValue(FunctionDeclaration declaration)
    {
        Declaration = declaration;
    }

    public FunctionDeclaration Declaration { get; }

    public override string GetDisplayText()
    {
        return $"fun ({string.Join(", ", Declaration.Parameters)})";
    }
}
