namespace StackMachine.Core.Instructions;

public sealed record FunctionInstruction(string Label, IReadOnlyList<string> Parameters) : Instruction;
