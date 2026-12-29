using System.Text;

using Wasmtime;

namespace OpaDotNet.Wasm.Internal.V13;

/// <summary>
/// Reads OPA values directly from the WASM memory, because ABI has no functions to inspect them.
/// </summary>
/// <remarks>
/// See https://github.com/open-policy-agent/opa/blob/main/wasm/src/value.h for the memory layout.
/// </remarks>
internal static class DataReader
{
    private const byte ObjectType = 6;

    // opa_object_t: { type, buckets, n, len }
    private const int ObjectBuckets = 4;

    private const int ObjectBucketsCount = 8;

    // opa_object_elem_t: { k, v, next }
    private const int ElementValue = 4;

    private const int ElementNext = 8;

    // opa_string_t: { type, free, len, v }
    private const int StringLength = 4;

    private const int StringValue = 8;

    private const int PointerSize = 4;

    /// <summary>
    /// Checks that all existing parents of the path are objects.
    /// </summary>
    /// <returns>
    /// <c>false</c> if one of the parents is not an object; <c>true</c> if it's safe to remove the path, even if it doesn't exist.
    /// </returns>
    public static bool CanRemove(Memory memory, nint data, IReadOnlyList<string> path)
    {
        var current = data;

        for (var i = 0; i < path.Count; i++)
        {
            if (memory.ReadByte(current) != ObjectType)
                return false;

            if (i == path.Count - 1)
                break;

            current = Find(memory, current, path[i]);

            if (current == nint.Zero)
                break;
        }

        return true;
    }

    // Pointers are unsigned 32-bit integers.
    private static nint ReadPointer(Memory memory, nint address) => (nint)(uint)memory.ReadInt32(address);

    private static nint Find(Memory memory, nint obj, string key)
    {
        if (key == null)
            return nint.Zero;

        var keyBytes = Encoding.UTF8.GetBytes(key);
        var buckets = ReadPointer(memory, obj + ObjectBuckets);
        var count = memory.ReadInt32(obj + ObjectBucketsCount);

        for (var i = 0; i < count; i++)
        {
            var element = ReadPointer(memory, buckets + i * PointerSize);

            while (element != nint.Zero)
            {
                var elementKey = ReadPointer(memory, element);
                var length = memory.ReadInt32(elementKey + StringLength);

                if (length == keyBytes.Length)
                {
                    var value = memory.GetSpan(ReadPointer(memory, elementKey + StringValue), length);

                    if (value.SequenceEqual(keyBytes))
                        return ReadPointer(memory, element + ElementValue);
                }

                element = ReadPointer(memory, element + ElementNext);
            }
        }

        return nint.Zero;
    }
}