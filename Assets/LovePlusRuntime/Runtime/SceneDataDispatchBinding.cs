using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public sealed class SceneDataDispatchResolution
    {
        internal SceneDataDispatchResolution(
            string operation,
            IReadOnlyList<SceneDataRecord> records,
            string tokenHex)
        {
            Operation = operation;
            Records = records ?? Array.Empty<SceneDataRecord>();
            TokenHex = tokenHex;
        }

        public string Operation { get; }
        public IReadOnlyList<SceneDataRecord> Records { get; }
        public string TokenHex { get; }
        public bool IsRecordDispatch => Records.Count != 0;
    }

    /// <summary>
    /// Resolves Scenario IR record dispatch operands against the paired
    /// SceneData object. DISPATCH_ID and DISPATCH_ID_GROUP are zero-based record
    /// indexes. Opcode 0x16 is resolved by ScenarioScriptCatalog instead.
    /// </summary>
    public sealed class SceneDataDispatchBinding
    {
        private readonly Dictionary<int, SceneDataRecord> records;

        public SceneDataDispatchBinding(SceneDataObject sceneObject)
        {
            SceneObject = sceneObject ?? throw new ArgumentNullException(nameof(sceneObject));
            records = new Dictionary<int, SceneDataRecord>();
            foreach (var record in sceneObject.records ?? Array.Empty<SceneDataRecord>())
            {
                if (record == null || record.index < 0 || records.ContainsKey(record.index))
                {
                    throw new FormatException(
                        $"SceneData object {sceneObject.id} contains a null, negative, or repeated record index.");
                }
                records.Add(record.index, record);
            }
        }

        public SceneDataObject SceneObject { get; }

        public SceneDataDispatchResolution Resolve(ScenarioOperation operation)
        {
            if (operation == null)
            {
                throw new ArgumentNullException(nameof(operation));
            }

            switch (operation.op)
            {
                case "dispatch_id":
                    return new SceneDataDispatchResolution(
                        operation.op,
                        Array.AsReadOnly(new[] { RequireRecord(operation.dispatch_id) }),
                        null);
                case "dispatch_id_group":
                {
                    var ids = operation.dispatch_ids ?? Array.Empty<int>();
                    if (ids.Length < 2 || ids.Length > 6)
                    {
                        throw new FormatException(
                            $"SceneData object {SceneObject.id} has an invalid dispatch group shape.");
                    }
                    var resolved = ids.Select(RequireRecord).ToArray();
                    var kinds = resolved.Select(record => record.kind).Distinct().ToArray();
                    if (kinds.Length != 1)
                    {
                        throw new FormatException(
                            $"SceneData object {SceneObject.id} dispatch group mixes record kinds.");
                    }
                    return new SceneDataDispatchResolution(
                        operation.op, Array.AsReadOnly(resolved), null);
                }
                case "dispatch_token64":
                    throw new InvalidOperationException(
                        "DISPATCH_TOKEN64 is a nested script call, not a SceneData record dispatch.");
                default:
                    throw new NotSupportedException(
                        $"Operation {operation.op ?? "<missing>"} is not a Scenario dispatch operation.");
            }
        }

        private SceneDataRecord RequireRecord(int recordIndex)
        {
            if (!records.TryGetValue(recordIndex, out var record))
            {
                throw new FormatException(
                    $"SceneData object {SceneObject.id} has no record {recordIndex} for Scenario dispatch.");
            }
            return record;
        }
    }
}
