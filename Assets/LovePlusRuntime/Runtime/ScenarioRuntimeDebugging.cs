using System;
using System.Collections.Generic;
using System.Linq;

namespace LovePlus.Scenario
{
    public enum ScenarioDebugRunMode
    {
        Continue,
        StepOperation,
        NextCommand
    }

    public enum ScenarioDebugPauseReason
    {
        Entry,
        Step,
        NativeBreakpoint,
        SourceOffsetBreakpoint,
        ScriptCallBreakpoint,
        ErrorBreakpoint
    }

    [Serializable]
    public sealed class ScenarioDebugLocation
    {
        public int objectIndex;
        public string block;
        public int sourceOffset;
        public int[] sourceOffsets = Array.Empty<int>();
        public string operation;
        public long functionId;
        public string function;
        public string token;
        public bool isTerminator;
        public int tokenDepth;
        public int step;

        internal string Key => objectIndex + ":" + block + ":" + sourceOffset + ":" +
            operation + ":" + step + ":" + tokenDepth;

        internal bool IsCommand => operation == "call_native" ||
            operation == "dispatch_id" ||
            operation == "dispatch_id_group" ||
            operation == "dispatch_token64";
    }

    [Serializable]
    public sealed class ScenarioDebugPause
    {
        public ScenarioDebugPauseReason reason;
        public ScenarioDebugLocation location;
        public string message;
        public string exceptionType;
    }

    [Serializable]
    public sealed class ScenarioDebugSlotValue
    {
        public string domain;
        public int slot;
        public uint value;
    }

    [Serializable]
    public sealed class ScenarioDebugCallFrameSnapshot
    {
        public int objectIndex;
        public string block;
        public int nextOperationIndex;
        public int dispatchSourceOffset;
        public uint condition;
    }

    [Serializable]
    public sealed class ScenarioRuntimeDebugSnapshot
    {
        public string status;
        public ScenarioDebugPause pause;
        public ScenarioDebugLocation location;
        public uint accumulator;
        public uint condition;
        public ScenarioDebugSlotValue[] arguments = Array.Empty<ScenarioDebugSlotValue>();
        public ScenarioDebugSlotValue[] locals = Array.Empty<ScenarioDebugSlotValue>();
        public ScenarioDebugSlotValue[] globals = Array.Empty<ScenarioDebugSlotValue>();
        public ScenarioDebugCallFrameSnapshot[] callStack =
            Array.Empty<ScenarioDebugCallFrameSnapshot>();
        public string pendingTicket;
        public string error;
        public int executedSteps;
    }

    public sealed class ScenarioRuntimeDebugger
    {
        private readonly HashSet<long> nativeBreakpoints = new HashSet<long>();
        private readonly HashSet<int> sourceOffsetBreakpoints = new HashSet<int>();
        private ScenarioDebugRunMode runMode;
        private string ignoredLocationKey;
        private bool entryObserved;

        public bool PauseOnEntry { get; set; }
        public bool PauseOnScriptCall { get; set; }
        public bool PauseOnError { get; set; }
        public IReadOnlyCollection<long> NativeBreakpoints => nativeBreakpoints;
        public IReadOnlyCollection<int> SourceOffsetBreakpoints => sourceOffsetBreakpoints;

        public bool AddNativeBreakpoint(long functionId)
        {
            if (functionId <= 0 || functionId > uint.MaxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(functionId));
            }
            return nativeBreakpoints.Add(functionId);
        }

        public bool RemoveNativeBreakpoint(long functionId) =>
            nativeBreakpoints.Remove(functionId);

        public bool AddSourceOffsetBreakpoint(int sourceOffset)
        {
            if (sourceOffset < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(sourceOffset));
            }
            return sourceOffsetBreakpoints.Add(sourceOffset);
        }

        public bool RemoveSourceOffsetBreakpoint(int sourceOffset) =>
            sourceOffsetBreakpoints.Remove(sourceOffset);

        public void ClearBreakpoints()
        {
            nativeBreakpoints.Clear();
            sourceOffsetBreakpoints.Clear();
            PauseOnScriptCall = false;
        }

        internal bool HasActiveBeforeChecks =>
            PauseOnEntry ||
            PauseOnScriptCall ||
            runMode != ScenarioDebugRunMode.Continue ||
            ignoredLocationKey != null ||
            nativeBreakpoints.Count > 0 ||
            sourceOffsetBreakpoints.Count > 0;

        internal void NoteEntryObserved() => entryObserved = true;

        internal void ResetExecution()
        {
            runMode = ScenarioDebugRunMode.Continue;
            ignoredLocationKey = null;
            entryObserved = false;
        }

        internal void ResumeFrom(ScenarioDebugLocation location, ScenarioDebugRunMode mode)
        {
            runMode = mode;
            ignoredLocationKey = location?.Key;
        }

        internal void ResumeAfterSkip()
        {
            runMode = ScenarioDebugRunMode.Continue;
            ignoredLocationKey = null;
        }

        internal bool TryPauseBefore(
            ScenarioDebugLocation location,
            out ScenarioDebugPauseReason reason)
        {
            if (location == null)
            {
                throw new ArgumentNullException(nameof(location));
            }

            if (ignoredLocationKey == location.Key)
            {
                ignoredLocationKey = null;
                reason = default;
                return false;
            }

            if (!entryObserved)
            {
                entryObserved = true;
                if (PauseOnEntry)
                {
                    reason = ScenarioDebugPauseReason.Entry;
                    return true;
                }
            }

            if (runMode == ScenarioDebugRunMode.StepOperation)
            {
                reason = ScenarioDebugPauseReason.Step;
                return true;
            }
            if (runMode == ScenarioDebugRunMode.NextCommand && location.IsCommand)
            {
                reason = ScenarioDebugPauseReason.Step;
                return true;
            }
            if (location.operation == "call_native" &&
                nativeBreakpoints.Contains(location.functionId))
            {
                reason = ScenarioDebugPauseReason.NativeBreakpoint;
                return true;
            }
            if (location.sourceOffsets.Any(sourceOffsetBreakpoints.Contains))
            {
                reason = ScenarioDebugPauseReason.SourceOffsetBreakpoint;
                return true;
            }
            if (PauseOnScriptCall && location.operation == "dispatch_token64")
            {
                reason = ScenarioDebugPauseReason.ScriptCallBreakpoint;
                return true;
            }

            reason = default;
            return false;
        }
    }
}
