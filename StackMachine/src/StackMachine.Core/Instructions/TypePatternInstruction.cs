namespace StackMachine.Core.Instructions;

public sealed record TypePatternInstruction(PatternValueKind Kind) : Instruction;
