using Interpreter.Runtime.Exceptions;
using Language.Runtime.Values;

namespace Interpreter.Runtime.State;

internal sealed class RuntimeState
{
    private readonly List<Dictionary<string, RuntimeValue>> _scopes =
        new() { new(StringComparer.Ordinal) };

    private readonly Stack<int> _declarationScopeDepths = new();

    public int ScopeDepth => _scopes.Count;

    public RuntimeValue GetValue(string variableName)
    {
        for (int index = _scopes.Count - 1; index >= 0; index--)
        {
            if (_scopes[index].TryGetValue(variableName, out RuntimeValue? value))
            {
                return value;
            }
        }

        throw CreateUndefinedVariableError(variableName);
    }

    public void SetValue(string variableName, RuntimeValue value)
    {
        for (int index = _scopes.Count - 1; index >= 0; index--)
        {
            if (_scopes[index].ContainsKey(variableName))
            {
                _scopes[index][variableName] = value;
                return;
            }
        }

        if (_declarationScopeDepths.Count > 0)
        {
            throw CreateUndefinedVariableError(variableName);
        }

        _scopes[0][variableName] = value;
    }

    public void PushScope(IReadOnlyDictionary<string, RuntimeValue> bindings)
    {
        _scopes.Add(new Dictionary<string, RuntimeValue>(bindings, StringComparer.Ordinal));
    }

    public void PushDeclarationScope(IReadOnlyList<string> declarations)
    {
        var variables = new Dictionary<string, RuntimeValue>(declarations.Count, StringComparer.Ordinal);
        var initialValue = new IntegerValue(0);

        foreach (string name in declarations)
        {
            variables.TryAdd(name, initialValue);
        }

        _scopes.Add(variables);
        _declarationScopeDepths.Push(_scopes.Count);
    }

    public void PopScope()
    {
        if (_scopes.Count == 1)
        {
            throw new InvalidOperationException("Cannot remove the global scope");
        }

        if (_declarationScopeDepths.TryPeek(out int depth) && depth == _scopes.Count)
        {
            _declarationScopeDepths.Pop();
        }

        _scopes.RemoveAt(_scopes.Count - 1);
    }

    public void RestoreScopeDepth(int depth)
    {
        while (_scopes.Count > depth)
        {
            PopScope();
        }
    }

    private static InterpreterRuntimeException CreateUndefinedVariableError(string variableName)
    {
        return new InterpreterRuntimeException($"Variable {variableName} is not defined");
    }
}
