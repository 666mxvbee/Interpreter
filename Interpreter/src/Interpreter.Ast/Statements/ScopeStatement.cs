using Interpreter.Ast.Declarations;

namespace Interpreter.Ast.Statements;

public sealed record ScopeStatement(
    IReadOnlyList<Declaration> Declarations,
    Statement Body) : Statement
{
    public ScopeStatement(IReadOnlyList<string> declarations, Statement body)
        : this(declarations.Select(name => new VariableDeclaration(name)).ToArray(), body)
    {
    }
}
