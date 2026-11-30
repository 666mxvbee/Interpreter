namespace Interpreter.Ast.Statements;

public sealed record ScopeStatement(
    IReadOnlyList<string> Declarations,
    Statement Body) : Statement;
