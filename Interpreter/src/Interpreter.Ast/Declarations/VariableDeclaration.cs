namespace Interpreter.Ast.Declarations;

public sealed record VariableDeclaration(string Name) : Declaration(Name);
