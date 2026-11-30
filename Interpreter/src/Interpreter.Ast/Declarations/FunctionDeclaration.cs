using Interpreter.Ast.Statements;

namespace Interpreter.Ast.Declarations;

public sealed record FunctionDeclaration(
    string Name,
    IReadOnlyList<string> Parameters,
    Statement Body) : Declaration(Name);
