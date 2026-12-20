namespace StackMachine.Core.Instructions;

public sealed record CallInstruction(int ArgumentCount) : Instruction;
