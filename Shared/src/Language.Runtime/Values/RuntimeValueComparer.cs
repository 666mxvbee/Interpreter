using Language.Runtime.Exceptions;

namespace Language.Runtime.Values;

public static class RuntimeValueComparer
{
    public static int Compare(RuntimeValue left, RuntimeValue right)
    {
        return CompareCore(left, right)
            ?? throw new LanguageRuntimeException("Comparison requires values of the same type");
    }

    internal static bool AreEqual(RuntimeValue left, RuntimeValue right)
    {
        return CompareCore(left, right) == 0;
    }

    private static int? CompareCore(RuntimeValue left, RuntimeValue right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        var pending = new Stack<Comparison>();
        var active = new HashSet<(RuntimeValue Left, RuntimeValue Right)>();
        pending.Push(new Comparison(left, right, 0, false));

        while (pending.TryPop(out Comparison item))
        {
            if (item.Exit)
            {
                active.Remove((item.Left, item.Right));
                continue;
            }

            if (item.Depth > RuntimeLimits.MaximumNestingDepth)
            {
                throw new LanguageRuntimeException("Comparison nesting depth limit exceeded");
            }

            switch (item.Left, item.Right)
            {
                case (IntegerValue first, IntegerValue second):
                    int numberOrder = first.Value.CompareTo(second.Value);
                    if (numberOrder != 0)
                    {
                        return numberOrder;
                    }

                    continue;

                case (StringValue first, StringValue second):
                    int byteOrder = first.CompareBytes(second);
                    if (byteOrder != 0)
                    {
                        return byteOrder;
                    }

                    continue;

                case (SExpressionValue first, SExpressionValue second):
                    int tagOrder = string.CompareOrdinal(first.Tag, second.Tag);
                    if (tagOrder != 0)
                    {
                        return tagOrder;
                    }

                    break;

                case (ArrayValue, ArrayValue):
                    break;

                default:
                    if (item.Left.GetType() == item.Right.GetType())
                    {
                        throw new LanguageRuntimeException($"Cannot compare values of type {item.Left.GetType().Name}");
                    }

                    return null;
            }

            int length = item.Left.GetLength();
            int lengthOrder = length.CompareTo(item.Right.GetLength());
            if (lengthOrder != 0)
            {
                return lengthOrder;
            }

            if (!active.Add((item.Left, item.Right)))
            {
                throw new LanguageRuntimeException(item.Left is ArrayValue
                    ? "Cannot compare cyclic arrays"
                    : "Cannot compare cyclic S-expressions");
            }

            pending.Push(item with { Exit = true });

            for (int index = length - 1; index >= 0; index--)
            {
                pending.Push(new Comparison(
                    item.Left.GetElement(index), item.Right.GetElement(index), item.Depth + 1, false));
            }
        }

        return 0;
    }

    private readonly record struct Comparison(RuntimeValue Left, RuntimeValue Right, int Depth, bool Exit);
}
