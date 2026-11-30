using System;
using System.Collections.Generic;
using HarmonyLib;
using TaleWorlds.Library;

namespace SOTOR.AbilitySystem
{

    internal static class SotorConsoleGate
    {
        private const string Prefix = "sotor.";

        internal const string Disabled = "SOTOR's console commands are developer tools and are off. Turn on Mod Options > SOTOR > Developer > Developer Console Commands to use them.";

        internal static bool Blocks(string name) =>
            !SotorSettings.EnableDeveloperCommands && name != null && name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);
    }

    [HarmonyPatch(typeof(CommandLineFunctionality), nameof(CommandLineFunctionality.CallFunction),
        new[] { typeof(string), typeof(string), typeof(bool) },
        new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
    internal static class SotorConsoleGateTextArgs
    {
        private static bool Prefix(string concatName, ref string __result, ref bool found)
        {
            if (!SotorConsoleGate.Blocks(concatName)) return true;
            found = true;
            __result = SotorConsoleGate.Disabled;
            return false;
        }
    }

    [HarmonyPatch(typeof(CommandLineFunctionality), nameof(CommandLineFunctionality.CallFunction),
        new[] { typeof(string), typeof(List<string>), typeof(bool) },
        new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
    internal static class SotorConsoleGateListArgs
    {
        private static bool Prefix(string concatName, ref string __result, ref bool found)
        {
            if (!SotorConsoleGate.Blocks(concatName)) return true;
            found = true;
            __result = SotorConsoleGate.Disabled;
            return false;
        }
    }
}
