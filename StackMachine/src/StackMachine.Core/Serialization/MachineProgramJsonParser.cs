using StackMachine.Core.Instructions;
using System.Text.Json;

namespace StackMachine.Core.Serialization;

public static class MachineProgramJsonParser
{
    public static IReadOnlyList<Instruction> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;

        if (root.ValueKind != JsonValueKind.Array)
        {
            throw new MachineProgramJsonException(
                $"$: expected array, got {root.ValueKind}");
        }

        var instructions = new List<Instruction>(
            root.GetArrayLength());

        int index = 0;

        foreach (JsonElement element in root.EnumerateArray())
        {
            instructions.Add(
                ParseInstruction(element, $"$[{index}]"));

            index++;
        }

        return instructions.ToArray();
    }

    private static Instruction ParseInstruction(
        JsonElement element,
        string path)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            string instructionName = element.GetString()
                                     ?? throw new MachineProgramJsonException(
                                         $"{path}: instruction cannot be null");

            return instructionName switch
            {
                "READ" => new ReadInstruction(),
                "WRITE" => new WriteInstruction(),
                "LENGTH" => new LengthInstruction(),
                "ELEM" => new ElementInstruction(),
                "SET" => new SetElementInstruction(),
                "DUP" => new DuplicateInstruction(),
                "DROP" => new DropInstruction(),
                "SCOPE" => new ScopeInstruction(),
                "BLOCK" => new BlockInstruction(),
                "RESULT" => new ResultInstruction(),
                "RET" => new ReturnInstruction(),
                "ENTER" => new EnterScopeInstruction(),
                "LEAVE" => new LeaveScopeInstruction(),
                "MF" => new MatchFailureInstruction(),

                _ => throw new MachineProgramJsonException(
                    $"{path}: unknown instruction: \"{instructionName}\""),
            };
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new MachineProgramJsonException(
                $"{path}: expected a string or an object, got {element.ValueKind}");
        }

        JsonProperty property = GetOnlyProperty(element, path);
        string propertyPath = $"{path}.{property.Name}";

        return property.Name switch
        {
            "LD" => new LoadInstruction(
                ParseStringArgument(property.Value, propertyPath)),

            "ST" => new StoreInstruction(
                ParseStringArgument(property.Value, propertyPath)),

            "CONST" => new ConstantInstruction(
                ParseConstant(property.Value, propertyPath)),

            "STRING" => new StringInstruction(
                ParseStringArgument(property.Value, propertyPath)),

            "ARRAY" => new ArrayInstruction(
                ParseCount(property.Value, propertyPath)),

            "SEXP" => ParseSExpression(property.Value, propertyPath),

            "FUN" => ParseFunction(property.Value, propertyPath),

            "CALL" => new CallInstruction(ParseCount(property.Value, propertyPath)),

            "PATT" => ParsePattern(property.Value, propertyPath),

            "BINOP" => new BinaryOperationInstruction(
                ParseBinaryOperator(property.Value, propertyPath)),

            "LABEL" => new LabelInstruction(
                ParseStringArgument(property.Value, propertyPath)),

            "JMP" => new JumpInstruction(
                ParseStringArgument(property.Value, propertyPath)),

            "JZ" => new JumpIfZeroInstruction(
                ParseStringArgument(property.Value, propertyPath)),

            "JNZ" => new JumpIfNotZeroInstruction(
                ParseStringArgument(property.Value, propertyPath)),

            _ => throw new MachineProgramJsonException(
                $"{path}: unknown instruction \"{property.Name}\""),
        };
    }

    private static FunctionInstruction ParseFunction(JsonElement element, string path)
    {
        EnsureObjectPropertyCount(element, path, 2);
        if (!element.TryGetProperty("label", out JsonElement label)
            || !element.TryGetProperty("parameters", out JsonElement parameters)
            || parameters.ValueKind != JsonValueKind.Array)
        {
            throw new MachineProgramJsonException($"{path}: expected a label and parameter array");
        }

        string target = ParseStringArgument(label, $"{path}.label");
        string[] names = parameters.EnumerateArray()
            .Select((item, index) => ParseStringArgument(item, $"{path}.parameters[{index}]"))
            .ToArray();
        if (target.Length == 0 || names.Any(name => name.Length == 0))
        {
            throw new MachineProgramJsonException($"{path}: empty label or parameter name");
        }

        return new FunctionInstruction(target, names);
    }

    private static int ParseConstant(
        JsonElement element,
        string path)
    {
        if (element.ValueKind == JsonValueKind.Number
            && element.TryGetInt32(out int value))
        {
            return value;
        }

        throw new MachineProgramJsonException(
            $"{path}: constant must be a 32-bit integer");
    }

    private static int ParseCount(JsonElement element, string path)
    {
        int count = ParseConstant(element, path);

        if (count < 0)
        {
            throw new MachineProgramJsonException($"{path}: expected a non-negative count");
        }

        return count;
    }

    private static SExpressionInstruction ParseSExpression(JsonElement element, string path)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() != 2)
        {
            throw new MachineProgramJsonException($"{path}: expected [tag, argumentCount]");
        }

        string tag = ParseStringArgument(element[0], $"{path}[0]");

        if (tag.Length == 0 || !char.IsAsciiLetter(tag[0])
            || tag.Skip(1).Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '_' and not '\''))
        {
            throw new MachineProgramJsonException($"{path}[0]: invalid constructor tag \"{tag}\"");
        }

        return new SExpressionInstruction(tag, ParseCount(element[1], $"{path}[1]"));
    }

    private static Instruction ParsePattern(JsonElement element, string path)
    {
        if (element.ValueKind == JsonValueKind.String)
        {
            PatternValueKind kind = element.GetString() switch
            {
                "int" => PatternValueKind.Number,
                "string" => PatternValueKind.Text,
                "array" => PatternValueKind.Array,
                "sexp" => PatternValueKind.SExpression,
                string name => throw new MachineProgramJsonException($"{path}: unknown pattern type \"{name}\""),
                _ => throw new MachineProgramJsonException($"{path}: expected a pattern type"),
            };

            return new TypePatternInstruction(kind);
        }

        JsonProperty descriptor = GetOnlyProperty(element, path);
        if (descriptor.Name != "tag")
        {
            throw new MachineProgramJsonException($"{path}: expected a tag descriptor");
        }

        string tagPath = $"{path}.tag";
        JsonElement tag = descriptor.Value;
        EnsureObjectPropertyCount(tag, tagPath, 2);
        if (!tag.TryGetProperty("name", out JsonElement nameElement)
            || !tag.TryGetProperty("length", out JsonElement lengthElement))
        {
            throw new MachineProgramJsonException($"{tagPath}: expected name and length properties");
        }

        string tagName = ParseStringArgument(nameElement, $"{tagPath}.name");
        if (tagName.Length == 0)
        {
            throw new MachineProgramJsonException($"{tagPath}.name: expected a non-empty tag");
        }

        return new TagPatternInstruction(tagName, ParseCount(lengthElement, $"{tagPath}.length"));
    }

    private static BinaryOperator ParseBinaryOperator(
        JsonElement element,
        string path)
    {
        string value = ParseStringArgument(element, path);

        return value switch
        {
            "!!" => BinaryOperator.LogicalOr,
            "&&" => BinaryOperator.LogicalAnd,

            "==" => BinaryOperator.Equal,
            "!=" => BinaryOperator.NotEqual,
            ">" => BinaryOperator.GreaterThan,
            ">=" => BinaryOperator.GreaterThanOrEqual,
            "<" => BinaryOperator.LessThan,
            "<=" => BinaryOperator.LessThanOrEqual,

            "+" => BinaryOperator.Add,
            "-" => BinaryOperator.Subtract,
            "*" => BinaryOperator.Multiply,
            "/" => BinaryOperator.Divide,
            "%" => BinaryOperator.Remainder,
            ":" => BinaryOperator.Cons,

            _ => throw new MachineProgramJsonException(
                $"{path}: unknown binary operator \"{value}\""),
        };
    }

    private static string ParseStringArgument(
        JsonElement element,
        string path)
    {
        if (element.ValueKind != JsonValueKind.String)
        {
            throw new MachineProgramJsonException(
                $"{path}: expected a string, got {element.ValueKind}");
        }

        return element.GetString()
            ?? throw new MachineProgramJsonException(
                $"{path}: string argument cannot be null");
    }

    private static JsonProperty GetOnlyProperty(
        JsonElement element,
        string path)
    {
        EnsureObjectPropertyCount(element, path, 1);

        foreach (JsonProperty property in element.EnumerateObject())
        {
            return property;
        }

        throw new MachineProgramJsonException(
            $"{path}: instruction object cannot be empty");
    }

    private static void EnsureObjectPropertyCount(
        JsonElement element,
        string path,
        int expectedCount)
    {
        EnsureObject(element, path);

        int actualCount = element.GetPropertyCount();

        if (actualCount != expectedCount)
        {
            throw new MachineProgramJsonException(
                $"{path}: expected {expectedCount} properties, "
                + $"got {actualCount}");
        }
    }

    private static void EnsureObject(
        JsonElement element,
        string path)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new MachineProgramJsonException(
                $"{path}: expected an object, got {element.ValueKind}");
        }
    }
}
