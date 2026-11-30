namespace Interpreter.Ast.Expressions;

public sealed record CallExpression(
    string Callee,
    IReadOnlyList<Expression> Arguments) : Expression;
