using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace LovePlus.Demo.Editor
{
    public static class LovePlusPresentationLogPolicySmokeTest
    {
        public static void RunFromCommandLine()
        {
            var types = new[] { LogType.Log, LogType.Warning, LogType.Error, LogType.Assert, LogType.Exception };
            var previous = types.ToDictionary(type => type, PlayerSettings.GetStackTraceLogType);
            var called = false;
            void Verify()
            {
                called = true;
                Require(PlayerSettings.GetStackTraceLogType(LogType.Log) == StackTraceLogType.None,
                    "Tester build still collects ordinary informational stacks");
                foreach (var type in types.Where(type => type != LogType.Log))
                    Require(PlayerSettings.GetStackTraceLogType(type) == previous[type],
                        "Tester build changed diagnostic stacks: " + type);
            }
            try
            {
                LovePlusDemoBuilder.WithPresentationLogPolicy(Verify);
                Require(called, "Tester policy skipped the build");
                foreach (var type in types)
                    Require(PlayerSettings.GetStackTraceLogType(type) == previous[type],
                        "Successful build leaked settings: " + type);
                var failure = new InvalidOperationException("Expected build failure");
                try
                {
                    LovePlusDemoBuilder.WithPresentationLogPolicy(() => { Verify(); throw failure; });
                    throw new Exception("Tester policy swallowed the build failure");
                }
                catch (InvalidOperationException exception) when (ReferenceEquals(exception, failure)) { }
                foreach (var type in types)
                    Require(PlayerSettings.GetStackTraceLogType(type) == previous[type],
                        "Failed build leaked settings: " + type);
                Debug.Log("LOVEPLUS_PRESENTATION_LOG_POLICY_SMOKE_OK");
            }
            finally
            {
                foreach (var type in types) PlayerSettings.SetStackTraceLogType(type, previous[type]);
            }
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }
    }
}
