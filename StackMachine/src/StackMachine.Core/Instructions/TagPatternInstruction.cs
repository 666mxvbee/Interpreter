namespace StackMachine.Core.Instructions;

public sealed record TagPatternInstruction(string Tag, int ArgumentCount) : Instruction;
