using Interpreter.Ast.Expressions;
using Interpreter.Runtime.Exceptions;
using Interpreter.Runtime.State;
using Interpreter.Runtime.Values;
using Language.Runtime;
using Language.Runtime.Arithmetic;
using Language.Runtime.Values;

namespace Interpreter.Runtime.Evaluation;

internal sealed class ExpressionEvaluator
{
    private readonly RuntimeState _state;
    private readonly Func<FunctionValue, RuntimeValue[], RuntimeValue> _invokeFunction;

    public ExpressionEvaluator(RuntimeState state, Func<FunctionValue, RuntimeValue[], RuntimeValue> invokeFunction)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(invokeFunction);
        _state = state;
        _invokeFunction = invokeFunction;
    }

    public RuntimeValue Evaluate(Expression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        var pending = new Stack<Evaluation>();
        var values = new Stack<RuntimeValue>();
        pending.Push(new Evaluation(expression, false, 0));

        while (pending.TryPop(out Evaluation item))
        {
            if (item.Depth > RuntimeLimits.MaximumNestingDepth)
            {
                throw new InterpreterRuntimeException("Expression nesting depth limit exceeded");
            }

            if (item.Function is { } function)
            {
                RuntimeValue[] arguments = PopElements(function.Declaration.Parameters.Count, values);
                values.Push(_invokeFunction(function, arguments));
                continue;
            }

            if (item.Expanded)
            {
                values.Push(Complete(item.Expression, values, _state.HasDeclarationScope));
                continue;
            }

            switch (item.Expression)
            {
                case ConstantExpression constant:
                    values.Push(new IntegerValue(constant.Value));
                    continue;
                case StringExpression text:
                    values.Push(new StringValue(text.Value));
                    continue;
                case VariableExpression variable:
                    values.Push(_state.GetValue(variable.Name));
                    continue;
                case CallExpression call:
                    pending.Push(item with { Function = ResolveFunction(call) });
                    PushElements(call.Arguments, item.Depth, pending);
                    continue;
            }

            pending.Push(item with { Expanded = true });

            switch (item.Expression)
            {
                case BinaryExpression binary:
                    PushOperands(binary.Left, binary.Right, item.Depth, pending);
                    break;
                case ElementExpression element:
                    PushOperands(element.Source, element.Index, item.Depth, pending);
                    break;
                case LengthExpression length:
                    pending.Push(new Evaluation(length.Source, false, item.Depth + 1));
                    break;
                case ArrayExpression array:
                    PushElements(array.Elements, item.Depth, pending);
                    break;
                case SExpressionExpression constructor:
                    PushElements(constructor.Arguments, item.Depth, pending);
                    break;
                default:
                    throw new InterpreterRuntimeException(
                        $"Unsupported expression type {item.Expression.GetType().Name}");
            }
        }

        return values.Pop();
    }

    private static void PushElements(IReadOnlyList<Expression> elements, int depth, Stack<Evaluation> pending)
    {
        for (int index = elements.Count - 1; index >= 0; index--)
        {
            pending.Push(new Evaluation(elements[index], false, depth + 1));
        }
    }

    private static RuntimeValue Complete(Expression expression, Stack<RuntimeValue> values, bool leftToRight)
    {
        switch (expression)
        {
            case BinaryExpression binary:
                (RuntimeValue left, RuntimeValue right) = PopOperands(values, leftToRight);
                return BinaryOperations.Evaluate(GetSymbol(binary.Operator), left, right);
            case ElementExpression:
                (RuntimeValue source, RuntimeValue index) = PopOperands(values, leftToRight);
                return source.GetElement(index.AsInteger());
            case LengthExpression:
                return new IntegerValue(values.Pop().GetLength());
            case ArrayExpression array:
                return new ArrayValue(PopElements(array.Elements.Count, values));
            case SExpressionExpression constructor:
                return new SExpressionValue(constructor.Tag, PopElements(constructor.Arguments.Count, values));
            default:
                throw new InterpreterRuntimeException($"Unsupported expression type {expression.GetType().Name}");
        }
    }

    private static (RuntimeValue Left, RuntimeValue Right) PopOperands(Stack<RuntimeValue> values, bool leftToRight)
    {
        RuntimeValue last = values.Pop();
        RuntimeValue first = values.Pop();
        return leftToRight ? (first, last) : (last, first);
    }

    private static RuntimeValue[] PopElements(int count, Stack<RuntimeValue> values)
    {
        var elements = new RuntimeValue[count];

        for (int index = count - 1; index >= 0; index--)
        {
            elements[index] = values.Pop();
        }

        return elements;
    }

    private static string GetSymbol(BinaryOperator operation)
    {
        return operation switch
        {
            BinaryOperator.LogicalOr => "!!",
            BinaryOperator.LogicalAnd => "&&",
            BinaryOperator.Equal => "==",
            BinaryOperator.NotEqual => "!=",
            BinaryOperator.LessThan => "<",
            BinaryOperator.LessThanOrEqual => "<=",
            BinaryOperator.GreaterThan => ">",
            BinaryOperator.GreaterThanOrEqual => ">=",
            BinaryOperator.Add => "+",
            BinaryOperator.Subtract => "-",
            BinaryOperator.Multiply => "*",
            BinaryOperator.Divide => "/",
            BinaryOperator.Remainder => "%",
            BinaryOperator.Cons => ":",
            _ => throw new InterpreterRuntimeException($"Unsupported binary operator {operation}"),
        };
    }

    private void PushOperands(Expression left, Expression right, int depth, Stack<Evaluation> pending)
    {
        bool leftToRight = _state.HasDeclarationScope;
        pending.Push(new Evaluation(leftToRight ? right : left, false, depth + 1));
        pending.Push(new Evaluation(leftToRight ? left : right, false, depth + 1));
    }

    private FunctionValue ResolveFunction(CallExpression call)
    {
        if (_state.GetValue(call.Callee) is not FunctionValue function)
        {
            throw new InterpreterRuntimeException($"Value {call.Callee} is not a function");
        }

        int expected = function.Declaration.Parameters.Count;
        if (call.Arguments.Count != expected)
        {
            throw new InterpreterRuntimeException(
                $"Function {call.Callee} expects {expected} arguments but received {call.Arguments.Count}");
        }

        return function;
    }

    private readonly record struct Evaluation(
        Expression Expression,
        bool Expanded,
        int Depth,
        FunctionValue? Function = null);
}
