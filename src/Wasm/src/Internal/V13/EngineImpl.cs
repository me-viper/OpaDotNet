using OpaDotNet.Wasm.Features;

using Wasmtime;

namespace OpaDotNet.Wasm.Internal.V13;

internal class EngineImpl<TAbi> : V12.EngineImpl<TAbi>, IUpdateDataFeature
    where TAbi : IOpaExportsAbi, IAbiInitializer<TAbi>
{
    public override Version AbiVersion => new(1, 3);

    public EngineImpl(Memory memory, Instance instance, JsonSerializerOptions? options = null)
        : base(memory, instance, options)
    {
    }

    // Base implementations reset heap to the pointer taken before previous stash, so it must be dropped first.
    public override void SetData(ReadOnlySpan<char> dataJson)
    {
        Abi.HeapBlocksStashClear();
        base.SetData(dataJson);
        Abi.HeapBlocksStash();
    }

    public override void SetDataFromBytes(ReadOnlySpan<byte> data)
    {
        Abi.HeapBlocksStashClear();
        base.SetDataFromBytes(data);
        Abi.HeapBlocksStash();
    }

    public override void SetData(Stream? data)
    {
        Abi.HeapBlocksStashClear();
        base.SetData(data);
        Abi.HeapBlocksStash();
    }

    public override void Reset()
    {
        Abi.HeapBlocksStashClear();
        base.Reset();
    }

    void IUpdateDataFeature.UpdateDataPath(ReadOnlySpan<char> dataJson, IEnumerable<string> path)
    {
        ArgumentNullException.ThrowIfNull(path);
        EnsureHasData();

        Abi.HeapBlocksRestore();

        try
        {
            var valPtr = WriteJsonString(dataJson);

            if (valPtr == nint.Zero)
                throw new OpaEvaluationException("Failed to update data: value is not a valid JSON");

            var pathPtr = WriteJson(path);
            var result = Abi.ValueAddPath(DataPtr, pathPtr, valPtr);

            Abi.ValueFree(pathPtr);

            if (result != OpaResult.Ok)
            {
                Abi.ValueFree(valPtr);
                throw new OpaEvaluationException($"Failed to update data: {result}");
            }
        }
        finally
        {
            CompleteUpdate();
        }
    }

    void IUpdateDataFeature.RemoveDataPath(IEnumerable<string> path)
    {
        ArgumentNullException.ThrowIfNull(path);
        EnsureHasData();

        var keys = path.ToArray();

        // opa_value_remove_path doesn't check type of the parent and corrupts memory if it's not an object.
        if (!DataReader.CanRemove(Memory, DataPtr, keys))
            throw new OpaEvaluationException($"Failed to update data: {OpaResult.InvalidType}");

        Abi.HeapBlocksRestore();

        try
        {
            var pathPtr = WriteJson(keys);
            var result = Abi.ValueRemovePath(DataPtr, pathPtr);

            Abi.ValueFree(pathPtr);

            if (result != OpaResult.Ok)
                throw new OpaEvaluationException($"Failed to update data: {result}");
        }
        finally
        {
            CompleteUpdate();
        }
    }

    private void EnsureHasData()
    {
        if (DataPtr == BasePtr)
            throw new OpaEvaluationException("Failed to update data: external data is not set");
    }

    // Must be called after failures too, otherwise free blocks are lost and the next update corrupts memory.
    private void CompleteUpdate()
    {
        Abi.HeapBlocksStash();
        EvalHeapPtr = Abi.HeapPrtGet();
    }
}