using System.Collections.Immutable;
using System.Globalization;

namespace OpaDotNet.Wasm.Rego;

/// <summary>
/// Port of <c>json.patch</c>, see https://github.com/open-policy-agent/opa/blob/main/v1/topdown/json.go.
/// Paths can go through sets, elements of a set are their own keys.
/// </summary>
internal static class RegoPatch
{
    private static readonly RegoValue Op = RegoValue.FromString("op");

    private static readonly RegoValue Path = RegoValue.FromString("path");

    private static readonly RegoValue From = RegoValue.FromString("from");

    private static readonly RegoValue Value = RegoValue.FromString("value");

    public static RegoValue Apply(RegoValue source, RegoValue operations)
    {
        if (operations.Kind != RegoValueKind.Array)
            throw Error("Patch must be an array of operations");

        // Document is null after the whole of it is removed.
        RegoValue? result = source;

        foreach (var operation in operations.Items)
            result = ApplyOperation(result, operation);

        return result ?? throw Error("The whole document is removed");
    }

    private static RegoValue? ApplyOperation(RegoValue? doc, RegoValue operation)
    {
        if (operation.Kind != RegoValueKind.Object)
            throw Error("Patch operation must be an object");

        var path = ParsePath(GetAttribute(operation, Path));
        var op = GetAttribute(operation, Op);

        if (op.Kind != RegoValueKind.String)
            throw Error("Attribute 'op' must be a string");

        switch (op.Text)
        {
            case "add":
                return Insert(doc, path, GetAttribute(operation, Value));

            case "remove":
                return Remove(doc, path);

            case "replace":
                return Insert(Remove(doc, path), path, GetAttribute(operation, Value));

            case "move":
            {
                var from = ParsePath(GetAttribute(operation, From));
                return Insert(Remove(doc, from), path, Get(doc, from));
            }

            case "copy":
                return Insert(doc, path, Get(doc, ParsePath(GetAttribute(operation, From))));

            case "test":
            {
                var expected = GetAttribute(operation, Value);
                var actual = Get(doc, path);

                return actual.Equals(expected) ? doc : throw Error($"Test failed. Expected: {expected}, found: {actual}");
            }

            default:
                throw Error($"Unrecognized op: '{op.Text}'");
        }
    }

    private static RegoValue GetAttribute(RegoValue operation, RegoValue name)
        => operation.Properties.GetValueOrDefault(name) ?? throw Error($"Missing required attribute '{name.Text}'");

    private static ReadOnlySpan<RegoValue> ParsePath(RegoValue path)
    {
        switch (path.Kind)
        {
            case RegoValueKind.String when path.Text.Length == 0:
                return [];

            case RegoValueKind.String:
                return path.Text.TrimStart('/')
                    .Split('/')
                    .Select(p => p.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal))
                    .Select(RegoValue.FromString)
                    .ToArray();

            case RegoValueKind.Array:
                return path.Items.ToArray();

            default:
                throw Error("Path must be a string or an array of path segments");
        }
    }

    private static RegoValue Get(RegoValue? doc, ReadOnlySpan<RegoValue> path)
    {
        var result = doc ?? throw Error("The whole document is removed");

        foreach (var key in path)
            result = GetChild(result, key);

        return result;
    }

    private static RegoValue GetChild(RegoValue parent, RegoValue key)
    {
        switch (parent.Kind)
        {
            case RegoValueKind.Object when parent.Properties.TryGetValue(key, out var value):
                return value;

            case RegoValueKind.Set when parent.Members.TryGetValue(key, out var member):
                return member;

            case RegoValueKind.Array:
                return parent.Items[GetIndex(parent, key, parent.Items.Count - 1)];

            default:
                throw Error($"Path segment {key} does not exist");
        }
    }

    private static RegoValue Insert(RegoValue? parent, ReadOnlySpan<RegoValue> path, RegoValue value)
    {
        if (path.IsEmpty)
            return value;

        if (parent == null)
            throw Error("The whole document is removed");

        var key = path[0];

        if (path.Length > 1)
            return ReplaceChild(parent, key, Insert(GetChild(parent, key), path[1..], value));

        return parent.Kind switch
        {
            RegoValueKind.Object => new(parent.Properties.SetItem(key, value)),
            RegoValueKind.Set when key.Equals(value) => new(parent.Members.Add(value)),
            RegoValueKind.Set => throw Error($"Set key {key} does not equal value to be inserted {value}"),
            RegoValueKind.Array => new(parent.Items.Insert(GetIndex(parent, key, parent.Items.Count), value)),
            _ => throw Error($"Path segment {key} is not inside of an object, array or set"),
        };
    }

    private static RegoValue? Remove(RegoValue? parent, ReadOnlySpan<RegoValue> path)
    {
        if (path.IsEmpty)
            return null;

        if (parent == null)
            throw Error("The whole document is removed");

        var key = path[0];
        var child = GetChild(parent, key);

        // Nested path is never empty here, so the result can't be null.
        if (path.Length > 1)
            return ReplaceChild(parent, key, Remove(child, path[1..])!);

        return parent.Kind switch
        {
            RegoValueKind.Object => new(parent.Properties.Remove(key)),
            RegoValueKind.Set => new(parent.Members.Remove(key)),
            _ => new(parent.Items.RemoveAt(GetIndex(parent, key, parent.Items.Count - 1))),
        };
    }

    private static RegoValue ReplaceChild(RegoValue parent, RegoValue key, RegoValue child) => parent.Kind switch
    {
        RegoValueKind.Object => new(parent.Properties.SetItem(key, child)),
        RegoValueKind.Set => new(parent.Members.Remove(key).Add(child)),
        _ => new(parent.Items.SetItem(GetIndex(parent, key, parent.Items.Count - 1), child)),
    };

    private static int GetIndex(RegoValue array, RegoValue key, int max)
    {
        int index;

        if (key is { Kind: RegoValueKind.String, Text: "-" })
            index = array.Items.Count;
        else if (key.Kind is not (RegoValueKind.String or RegoValueKind.Number)
            || (key.Text.StartsWith('0') && key.Text.Length > 1)
            || !int.TryParse(key.Text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out index))
        {
            throw Error($"Invalid array index {key}");
        }

        if (index < 0 || index > max)
            throw Error($"Array index {key} is out of bounds");

        return index;
    }

    private static OpaBuiltinException Error(string message) => new(message);
}