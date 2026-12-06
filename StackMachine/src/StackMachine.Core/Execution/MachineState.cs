using Language.Runtime.Exceptions;
using Language.Runtime.Formatting;
using Language.Runtime.Values;

namespace StackMachine.Core.Execution;

internal sealed class MachineState
{
    private readonly Stack<RuntimeValue> _stack = new();
    private readonly Queue<RuntimeValue> _input;
    private readonly List<(RuntimeValue Value, int Instruction)> _output = new();
    private VariableScope _scope = new(null);

    public MachineState(IEnumerable<RuntimeValue> input)
    {
        ArgumentNullException.ThrowIfNull(input);
        _input = new Queue<RuntimeValue>(input);
    }

    public int ProgramCounter { get; private set; }

    public int StackCount => _stack.Count;

    public void Push(RuntimeValue value)
    {
        _stack.Push(value);
    }

    public bool TryPop(out RuntimeValue? value)
    {
        return _stack.TryPop(out value);
    }

    public bool TryRead(out RuntimeValue? value)
    {
        return _input.TryDequeue(out value);
    }

    public bool TryLoad(string variableName, out RuntimeValue? value)
    {
        return FindBindingScope(variableName).Bindings.TryGetValue(variableName, out value);
    }

    public void Store(string variableName, RuntimeValue value)
    {
        VariableScope scope = _scope.Initializing ? _scope : FindBindingScope(variableName);
        scope.Bindings[variableName] = value;
    }

    public void BeginScope()
    {
        _scope = new VariableScope(_scope);
    }

    public void EnterScope()
    {
        if (!_scope.Initializing)
        {
            throw new LanguageRuntimeException("ENTER requires a scope being initialized");
        }

        _scope.Initializing = false;
    }

    public void LeaveScope()
    {
        _scope = _scope.Parent ?? throw new LanguageRuntimeException("LEAVE requires a local scope");
    }

    public void Write(RuntimeValue value)
    {
        _output.Add((value, ProgramCounter));
    }

    public void MoveNext()
    {
        ProgramCounter++;
    }

    public void JumpTo(int target)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(target);
        ProgramCounter = target;
    }

    public IReadOnlyList<RuntimeValue> CreateOutputSnapshot()
    {
        foreach ((RuntimeValue value, int instruction) in _output)
        {
            try
            {
                RuntimeValueFormatter.Format(value);
            }
            catch (LanguageRuntimeException exception)
            {
                throw new MachineExecutionException($"{exception.Message} at instruction {instruction}", exception);
            }
        }

        return _output.Select(item => item.Value).ToArray();
    }

    private VariableScope FindBindingScope(string name)
    {
        VariableScope scope = _scope;

        while (scope.Parent is { } parent && !scope.Bindings.ContainsKey(name))
        {
            scope = parent;
        }

        return scope;
    }

    private sealed class VariableScope(VariableScope? parent)
    {
        public VariableScope? Parent { get; } = parent;

        public Dictionary<string, RuntimeValue> Bindings { get; } = new(StringComparer.Ordinal);

        public bool Initializing { get; set; } = parent is not null;
    }
}
