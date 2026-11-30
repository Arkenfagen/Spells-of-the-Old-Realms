using System;
using System.Collections.Generic;

namespace SOTOR
{

    public static class SotorNextFrame
    {
        private static readonly List<Action> Pending = new List<Action>();

        public static void Run(Action action)
        {
            if (action != null) Pending.Add(action);
        }

        public static void Tick()
        {
            if (Pending.Count == 0) return;
            var now = Pending.ToArray();
            Pending.Clear();
            foreach (var action in now)
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Next-frame action failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }
    }
}
