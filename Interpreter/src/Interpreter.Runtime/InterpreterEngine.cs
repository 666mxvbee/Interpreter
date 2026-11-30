using Interpreter.Ast.Statements;
using Interpreter.Runtime.Evaluation;
using Interpreter.Runtime.Exceptions;
using Interpreter.Runtime.State;
using Interpreter.Runtime.Values;
using Language.Runtime.Formatting;
using Language.Runtime.Input;
using Language.Runtime.Values;

namespace Interpreter.Runtime;

public sealed class InterpreterEngine
{
    private const int MaximumCallDepth = 256;

    private readonly RuntimeState _state;
    private readonly ExpressionEvaluator _expressionEvaluator;
    private readonly Queue<RuntimeValue> _input;
    private readonly TextWriter _output;
    private readonly List<RuntimeValue> _writtenValues = new();
    private int _callDepth;

    public InterpreterEngine(TextReader input, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        _state = new RuntimeState();
        _expressionEvaluator = new ExpressionEvaluator(_state, InvokeFunction);
        _input = new Queue<RuntimeValue>(ValueInputReader.Parse(input.ReadToEnd()));
        _output = output;
    }

    public void Execute(Statement statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        int scopeDepth = _state.ScopeDepth;
        string? formattedOutput;

        try
        {
            ExecuteStatements(statement);
            formattedOutput = _writtenValues.Count == 0 ? null : RuntimeValueFormatter.FormatOutput(_writtenValues);
        }
        finally
        {
            _state.RestoreScopeDepth(scopeDepth);
            _writtenValues.Clear();
        }

        if (formattedOutput is not null)
        {
            _output.WriteLine(formattedOutput);
        }
    }

    private void ExecuteStatements(Statement statement)
    {
        var pending = new Stack<Statement>();
        pending.Push(statement);

        while (pending.TryPop(out Statement? current))
        {
            switch (current)
            {
                case SkipStatement:
                    break;
                case ExitScopeStatement:
                    _state.PopScope();
                    break;
                case SequenceStatement sequence:
                    pending.Push(sequence.Right);
                    pending.Push(sequence.Left);
                    break;
                case ScopeStatement scope:
                    _state.PushDeclarationScope(scope.Declarations);
                    pending.Push(new ExitScopeStatement());
                    pending.Push(scope.Body);
                    break;
                case AssignmentStatement assignment:
                    _state.SetValue(assignment.Destination, _expressionEvaluator.Evaluate(assignment.Source));
                    break;
                case SetStatement set:
                    ExecuteSet(set);
                    break;
                case ReadStatement read:
                    if (!_input.TryDequeue(out RuntimeValue? value))
                    {
                        throw new InterpreterRuntimeException("Input ended before a value could be read");
                    }

                    _state.SetValue(read.Destination, value);
                    break;
                case WriteStatement write:
                    _writtenValues.Add(_expressionEvaluator.Evaluate(write.Value));
                    break;
                case CallStatement call:
                    _ = _expressionEvaluator.Evaluate(call.Call);
                    break;
                case ReturnStatement result:
                    if (result.Value is { } valueExpression)
                    {
                        _state.SetReturnValue(_expressionEvaluator.Evaluate(valueExpression));
                    }

                    break;
                case IfStatement conditional:
                    pending.Push(_expressionEvaluator.Evaluate(conditional.Condition).AsInteger() != 0
                        ? conditional.ThenBranch
                        : conditional.ElseBranch);
                    break;
                case SwitchStatement selection:
                    ExecuteSwitch(selection, pending);
                    break;
                case WhileStatement loop:
                    if (_expressionEvaluator.Evaluate(loop.Condition).AsInteger() != 0)
                    {
                        pending.Push(loop);
                        pending.Push(loop.Body);
                    }

                    break;
                case DoWhileStatement loop:
                    pending.Push(new WhileStatement(loop.Condition, loop.Body));
                    pending.Push(loop.Body);
                    break;
                default:
                    throw new InterpreterRuntimeException($"Unsupported statement type {current.GetType().Name}");
            }
        }
    }

    private RuntimeValue InvokeFunction(FunctionValue function, RuntimeValue[] arguments)
    {
        if (_callDepth >= MaximumCallDepth)
        {
            throw new InterpreterRuntimeException($"Function call depth limit of {MaximumCallDepth} exceeded");
        }

        int scopeDepth = _state.ScopeDepth;
        _callDepth++;

        try
        {
            _state.PushCallScope(function.Declaration.Parameters, arguments);
            ExecuteStatements(function.Declaration.Body);
            return _state.GetReturnValue();
        }
        finally
        {
            _state.RestoreScopeDepth(scopeDepth);
            _callDepth--;
        }
    }

    private void ExecuteSwitch(SwitchStatement statement, Stack<Statement> pending)
    {
        RuntimeValue value = _expressionEvaluator.Evaluate(statement.Scrutinee);

        foreach (SwitchBranch branch in statement.Branches)
        {
            IReadOnlyDictionary<string, RuntimeValue>? bindings = PatternMatcher.Match(branch.Pattern, value);

            if (bindings is null)
            {
                continue;
            }

            _state.PushScope(bindings);
            pending.Push(new ExitScopeStatement());
            pending.Push(branch.Body);
            return;
        }

        throw new InterpreterRuntimeException($"match failure on {RuntimeValueFormatter.Format(value)}");
    }

    private void ExecuteSet(SetStatement statement)
    {
        bool leftToRight = _state.HasDeclarationScope;
        RuntimeValue first = _expressionEvaluator.Evaluate(leftToRight ? statement.Destination : statement.Value);
        RuntimeValue index = _expressionEvaluator.Evaluate(statement.Index);
        RuntimeValue last = _expressionEvaluator.Evaluate(leftToRight ? statement.Value : statement.Destination);
        RuntimeValue destination = leftToRight ? first : last;
        RuntimeValue value = leftToRight ? last : first;
        destination.SetElement(index.AsInteger(), value);
    }
}
