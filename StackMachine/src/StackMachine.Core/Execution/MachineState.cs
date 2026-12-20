using Language.Runtime.Exceptions;
using Language.Runtime.Formatting;
using Language.Runtime.Values;

namespace StackMachine.Core.Execution;

internal sealed class MachineState
{
    private const int MaximumCallDepth = 256;

    private readonly Stack<CallFrame> _calls = new();
    private readonly Queue<RuntimeValue> _input;
    private readonly List<(RuntimeValue Value, int Instruction)> _output = new();
    private Stack<RuntimeValue> _stack = new();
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
        if (!_scope.Initializing)
        {
            if (!scope.Bindings.TryGetValue(variableName, out RuntimeValue? current) && _scope.Strict)
            {
                throw new LanguageRuntimeException($"Undefined variable \"{variableName}\"");
            }

            if (current is MachineFunction)
            {
                throw new LanguageRuntimeException($"Cannot assign to function {variableName}");
            }
        }

        scope.Bindings[variableName] = value;
    }

    public void BeginScope(bool strict = false)
    {
        _scope = new VariableScope(_scope, strict);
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
        if (_calls.TryPeek(out CallFrame? frame) && _scope == frame.Parameters)
        {
            throw new LanguageRuntimeException("LEAVE cannot remove a call frame");
        }

        _scope = _scope.Parent ?? throw new LanguageRuntimeException("LEAVE requires a local scope");
    }

    public void Call(int entry, IReadOnlyList<string> names, IReadOnlyList<RuntimeValue> arguments)
    {
        if (_calls.Count >= MaximumCallDepth)
        {
            throw new LanguageRuntimeException("Function call depth limit exceeded");
        }

        if (names.Count != arguments.Count)
        {
            throw new LanguageRuntimeException($"Expected {names.Count} arguments, got {arguments.Count}");
        }

        BeginScope(strict: true);
        for (int i = 0; i < names.Count; i++)
        {
            Store(names[i], arguments[i]);
        }

        EnterScope();
        _calls.Push(new CallFrame(ProgramCounter + 1, _stack, _scope));
        _stack = new Stack<RuntimeValue>();
        JumpTo(entry);
    }

    public void SetResult(RuntimeValue value)
    {
        CurrentFrame().Result = value;
    }

    public void Return()
    {
        CallFrame frame = CurrentFrame();
        if (_scope != frame.Parameters || _stack.Count != 0)
        {
            throw new LanguageRuntimeException("Unbalanced function frame");
        }

        _calls.Pop();
        LeaveScope();
        _stack = frame.Operands;
        Push(frame.Result);
        JumpTo(frame.Resume);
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
        if (_calls.Count != 0)
        {
            throw new MachineExecutionException("Function ended without RET");
        }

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

    private CallFrame CurrentFrame()
    {
        return _calls.TryPeek(out CallFrame? frame)
            ? frame
            : throw new LanguageRuntimeException("No active function");
    }

    private sealed record CallFrame(int Resume, Stack<RuntimeValue> Operands, VariableScope Parameters)
    {
        public RuntimeValue Result { get; set; } = new IntegerValue(0);
    }

    private sealed class VariableScope(VariableScope? parent, bool strict = false)
    {
        public bool Strict { get; } = strict || parent?.Strict == true;

        public VariableScope? Parent { get; } = parent;

        public Dictionary<string, RuntimeValue> Bindings { get; } = new(StringComparer.Ordinal);

        public bool Initializing { get; set; } = parent is not null;
    }
}
