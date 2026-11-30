using Interpreter.Ast.Declarations;
using Interpreter.Runtime.Exceptions;
using Interpreter.Runtime.Values;
using Language.Runtime.Values;

namespace Interpreter.Runtime.State;

internal sealed class RuntimeState
{
    private const string ReturnSlot = "_ret_";
    private static readonly IntegerValue DefaultValue = new(0);

    private readonly List<Dictionary<string, RuntimeValue>> _scopes =
        new() { new(StringComparer.Ordinal) };

    private readonly Stack<int> _declarationScopeDepths = new();

    public int ScopeDepth => _scopes.Count;

    public bool HasDeclarationScope => _declarationScopeDepths.Count > 0;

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
        if (TrySetExistingValue(variableName, value))
        {
            return;
        }

        if (HasDeclarationScope)
        {
            throw CreateUndefinedVariableError(variableName);
        }

        _scopes[0][variableName] = value;
    }

    public void PushScope(IReadOnlyDictionary<string, RuntimeValue> bindings)
    {
        _scopes.Add(new Dictionary<string, RuntimeValue>(bindings, StringComparer.Ordinal));
    }

    public void PushDeclarationScope(IReadOnlyList<Declaration> declarations)
    {
        var variables = new Dictionary<string, RuntimeValue>(declarations.Count, StringComparer.Ordinal);

        foreach (Declaration declaration in declarations)
        {
            variables[declaration.Name] = declaration switch
            {
                VariableDeclaration => DefaultValue,
                FunctionDeclaration function => new FunctionValue(function),
                _ => throw new InterpreterRuntimeException($"Unsupported declaration type {declaration.GetType().Name}"),
            };
        }

        PushExplicitScope(variables);
    }

    public void PushCallScope(IReadOnlyList<string> parameters, RuntimeValue[] arguments)
    {
        var variables = new Dictionary<string, RuntimeValue>(parameters.Count + 1, StringComparer.Ordinal);

        for (int index = 0; index < parameters.Count; index++)
        {
            variables[parameters[index]] = arguments[index];
        }

        variables[ReturnSlot] = DefaultValue;
        PushExplicitScope(variables);
    }

    public RuntimeValue GetReturnValue()
    {
        return GetValue(ReturnSlot);
    }

    public void SetReturnValue(RuntimeValue value)
    {
        if (!TrySetExistingValue(ReturnSlot, value))
        {
            throw new InterpreterRuntimeException("Return with a value requires an active function call");
        }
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

    private void PushExplicitScope(Dictionary<string, RuntimeValue> variables)
    {
        _scopes.Add(variables);
        _declarationScopeDepths.Push(_scopes.Count);
    }

    private bool TrySetExistingValue(string variableName, RuntimeValue value)
    {
        for (int index = _scopes.Count - 1; index >= 0; index--)
        {
            Dictionary<string, RuntimeValue> scope = _scopes[index];

            if (scope.TryGetValue(variableName, out RuntimeValue? existing))
            {
                if (existing is FunctionValue)
                {
                    throw new InterpreterRuntimeException($"Variable {variableName} holds a function and cannot be assigned");
                }

                scope[variableName] = value;
                return true;
            }
        }

        return false;
    }
}
