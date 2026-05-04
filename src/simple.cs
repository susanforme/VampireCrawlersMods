using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime.Injection;
using Nosebleed.Pancake.GameLogic;
using Nosebleed.Pancake.Models;
using System.Collections.Generic;
using UnityEngine;

namespace VampireCreeperMod
{
    [BepInPlugin("com.vampire.creeper.uncappedbattlestats", "Uncapped Battle Stats Mod", "1.0.0")]
    public class UncappedBattleStatsMod : BasePlugin
    {
        internal static UncappedBattleStatsMod Instance { get; private set; }

        private static readonly HashSet<string> _loggedStats = new HashSet<string>();

        public override void Load()
        {
            Instance = this;

            var harmony = new Harmony("com.vampire.creeper.uncappedbattlestats");
            harmony.PatchAll();

            ClassInjector.RegisterTypeInIl2Cpp<UncappedBattleStatsRunner>();

            var go = new GameObject("UncappedBattleStatsRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.AddComponent<UncappedBattleStatsRunner>();

            Log.LogInfo("Uncapped Battle Stats Mod loaded.");
        }

        internal static void TryApplyToPlayer(PlayerModel player)
        {
            if (player == null) return;

            try
            {
                TryApplyToStats(player.PlayerStats);
            }
            catch { }
        }

        internal static void TryApplyToStats(PlayerStats stats)
        {
            if (stats == null) return;

            TryUncap(stats.Greed, "Greed");
            TryUncap(stats.Growth, "Growth");
            TryUncap(stats.Magnet, "Magnet");

            // Revival-related runtime state uses both charge and stack containers.
            TryUncap(stats.RevivalCharge, "RevivalCharge");
            TryUncap(stats.RevivalStacks, "RevivalStacks");
        }

        private static void TryUncap(SimpleStat stat, string statName)
        {
            if (stat == null) return;

            try
            {
                stat.Uncap();

                if (_loggedStats.Add(statName))
                {
                    Instance?.Log?.LogInfo("Removed in-run cap for " + statName + ".");
                }
            }
            catch { }
        }
    }

    public class UncappedBattleStatsRunner : MonoBehaviour
    {
        private float _nextRefreshTime;

        private void Update()
        {
            float now;
            try { now = Time.unscaledTime; }
            catch { now = Time.realtimeSinceStartup; }

            if (now < _nextRefreshTime) return;
            _nextRefreshTime = now + 1f;

            try
            {
                var player = UnityEngine.Object.FindFirstObjectByType<PlayerModel>();
                UncappedBattleStatsMod.TryApplyToPlayer(player);
            }
            catch { }
        }
    }

    [HarmonyPatch(typeof(PlayerModel), nameof(PlayerModel.InitRunValues))]
    public static class UncappedBattleStatsInitRunPatch
    {
        public static void Postfix(PlayerModel __instance)
        {
            UncappedBattleStatsMod.TryApplyToPlayer(__instance);
        }
    }

    [HarmonyPatch(typeof(PlayerModel), nameof(PlayerModel.ResetRunValues))]
    public static class UncappedBattleStatsResetRunPatch
    {
        public static void Postfix(PlayerModel __instance)
        {
            UncappedBattleStatsMod.TryApplyToPlayer(__instance);
        }
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.ResetValues))]
    public static class UncappedBattleStatsResetValuesPatch
    {
        public static void Postfix(PlayerStats __instance)
        {
            UncappedBattleStatsMod.TryApplyToStats(__instance);
        }
    }

    [HarmonyPatch(typeof(PlayerStats), nameof(PlayerStats.Load))]
    public static class UncappedBattleStatsLoadPatch
    {
        public static void Postfix(PlayerStats __instance)
        {
            UncappedBattleStatsMod.TryApplyToStats(__instance);
        }
    }
}
