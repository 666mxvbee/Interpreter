using Language.Runtime.Values;
using StackMachine.Core.Instructions;

namespace StackMachine.Core.Execution;

internal sealed class MachineFunction(FunctionInstruction definition) : RuntimeValue
{
    public FunctionInstruction Definition { get; } = definition;

    public override string GetDisplayText()
    {
        return $"fun ({string.Join(", ", Definition.Parameters)})";
    }
}
