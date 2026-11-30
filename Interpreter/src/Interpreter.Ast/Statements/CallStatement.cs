using Interpreter.Ast.Expressions;

namespace Interpreter.Ast.Statements;

public sealed record CallStatement(CallExpression Call) : Statement;
