using Interpreter.Ast.Expressions;

namespace Interpreter.Ast.Statements;

public sealed record ReturnStatement(Expression? Value) : Statement;
