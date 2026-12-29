using System;
using System.Collections.Generic;
using MelonLoader;
using UnityEngine;

namespace AutoMergePlugin
{
    // Throttled logging helpers shared by the 2.0.0 subsystems.
    public partial class AutoMergeMod
    {
        private readonly Dictionary<string, float> throttleLogUntil = new Dictionary<string, float>();

        private void LogWarningThrottled(string key, string message)
        {
            LogThrottled(key, message, 5f, true);
        }

        private void LogThrottled(string key, string message, float interval, bool warning = false)
        {
            try
            {
                float now = Time.unscaledTime;
                float until;
                if (throttleLogUntil.TryGetValue(key, out until) && now < until)
                    return;

                throttleLogUntil[key] = now + Math.Max(0.5f, interval);
                if (throttleLogUntil.Count > 400)
                    throttleLogUntil.Clear();

                if (warning)
                    MelonLogger.Warning(message ?? string.Empty);
                else
                    MelonLogger.Msg(message ?? string.Empty);
            }
            catch
            {
            }
        }
    }
}
