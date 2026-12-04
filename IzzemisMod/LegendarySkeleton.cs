using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Runecarved
{
    internal static class LegendarySkeleton
    {
        private const string Flag = "runecarved_legendary_skeleton";
        private const string Slot = "runecarved_legendary_skeleton_id";
        private const string Server = "runecarved_legendary_skeleton_server";
        private const string DataPrefix = "com.izzemi.runecarved.legendary_skeleton.";
        private const string PendingPrefix = "com.izzemi.runecarved.legendary_skeleton_pending.";
        private const string QueryRpc = "Runecarved_LegendarySkeletonQuery";
        private const string ResultRpc = "Runecarved_LegendarySkeletonResult";
        private const string DespawnRpc = "Runecarved_LegendarySkeletonDespawn";
        private static bool warned;
        private static float nextDespawnRequest;

        internal static void RegisterRpcs()
        {
            warned = false;
            nextDespawnRequest = 0f;
            ZRoutedRpc.instance.Register<ZDOID, ZDOID, long>(QueryRpc, Query);
            ZRoutedRpc.instance.Register<ZDOID, ZDOID>(ResultRpc, Result);
            ZRoutedRpc.instance.Register<ZDOID, ZDOID, long>(DespawnRpc, Despawn);
        }

        internal static bool IsSkeleton(Character character)
        {
            ZNetView view = character != null ? character.GetComponent<ZNetView>() : null;
            return view != null && view.IsValid() && view.GetZDO().GetBool(Flag);
        }

        internal static void Configure(Tameable tameable)
        {
            tameable.m_unsummonDistance = 0f;
            tameable.m_unsummonOnOwnerLogoutSeconds = 0f;
            TimedDestruction timed = tameable.GetComponent<TimedDestruction>();
            if (timed != null)
            {
                timed.CancelInvoke("DestroyNow");
            }
        }

        internal static void OnBlock(Humanoid humanoid)
        {
            if (!(humanoid is Player player) || player != Player.m_localPlayer ||
                !LegendaryItemCatalog.IsItem(player.GetCurrentBlocker(), "bone_tower_shield"))
            {
                return;
            }
            if (ZNet.instance == null || ZNetScene.instance == null ||
                ZDOMan.instance == null || ZRoutedRpc.instance == null ||
                player.m_nview == null || !player.m_nview.IsValid())
            {
                Warn("Legendary Bone Tower Shield cannot track its skeleton: network state is unavailable.");
                return;
            }

            string key = DataPrefix + ZNet.instance.GetWorldUID();
            ZDO playerZdo = player.m_nview.GetZDO();
            if (player.m_customData.TryGetValue(key, out string saved))
            {
                if (!TryParseSaved(saved, out ZDOID summon, out long server))
                {
                    return;
                }

                playerZdo.Set(Slot, summon);
                playerZdo.Set(Server, server);
                string rpc = player.m_customData.ContainsKey(PendingPrefix + ZNet.instance.GetWorldUID())
                    ? DespawnRpc : QueryRpc;
                ZRoutedRpc.instance.InvokeRoutedRPC(
                    ZRoutedRpc.instance.GetServerPeerID(), rpc, player.GetZDOID(), summon, server);
                return;
            }

            if (UnityEngine.Random.value >= 0.2f)
            {
                return;
            }

            GameObject prefab = ZNetScene.instance.GetPrefab("Skeleton_Friendly");
            if (prefab == null || prefab.GetComponent<ZNetView>() == null ||
                prefab.GetComponent<Tameable>() == null || prefab.GetComponent<Character>() == null)
            {
                Warn("Legendary Bone Tower Shield cannot find a valid friendly skeleton prefab.");
                return;
            }

            long serverId = ZNet.instance.IsServer() ? ZNet.GetUID() :
                (ZNet.instance.GetServerPeer() != null ? ZNet.instance.GetServerPeer().m_uid : 0L);
            if (serverId == 0L)
            {
                Warn("Legendary Bone Tower Shield cannot identify the server.");
                return;
            }
            GameObject instance = UnityEngine.Object.Instantiate(
                prefab, player.transform.position + player.transform.forward * 2f, player.transform.rotation);
            ZNetView view = instance.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                UnityEngine.Object.Destroy(instance);
                Warn("Legendary Bone Tower Shield could not create a networked skeleton.");
                return;
            }

            ZDO zdo = view.GetZDO();
            zdo.Persistent = true;
            zdo.Set(Flag, true);
            ZDOID summonId = zdo.m_uid;
            player.m_customData[key] = summonId.UserID + ":" + summonId.ID + ":" + serverId;
            playerZdo.Set(Slot, summonId);
            playerZdo.Set(Server, serverId);
            Tameable tameable = instance.GetComponent<Tameable>();
            Configure(tameable);
            instance.GetComponent<Character>().SetTamed(true);
            MonsterAI ai = instance.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.SetDespawnInDay(false);
                ai.SetEventCreature(false);
            }
            tameable.Command(player, false);
        }

        internal static void OnUnequip(Player player)
        {
            if (ZNet.instance == null)
            {
                Warn("Legendary Bone Tower Shield cannot despawn its skeleton: network state is unavailable.");
                return;
            }
            long world = ZNet.instance.GetWorldUID();
            if (player.m_customData.ContainsKey(DataPrefix + world))
            {
                player.m_customData[PendingPrefix + world] = "1";
                nextDespawnRequest = 0f;
                UpdatePending(player);
            }
        }

        internal static void UpdatePending(Player player)
        {
            if (ZNet.instance == null || ZDOMan.instance == null || ZRoutedRpc.instance == null ||
                player.m_nview == null || !player.m_nview.IsValid())
            {
                return;
            }
            long world = ZNet.instance.GetWorldUID();
            if (!player.m_customData.ContainsKey(PendingPrefix + world) ||
                Time.time < nextDespawnRequest)
            {
                return;
            }
            nextDespawnRequest = Time.time + 1f;
            if (!player.m_customData.TryGetValue(DataPrefix + world, out string saved))
            {
                Warn("Legendary Bone Tower Shield has a pending despawn without saved skeleton data.");
                return;
            }
            if (!TryParseSaved(saved, out ZDOID summon, out long server))
            {
                return;
            }
            ZDO playerZdo = player.m_nview.GetZDO();
            playerZdo.Set(Slot, summon);
            playerZdo.Set(Server, server);
            ZRoutedRpc.instance.InvokeRoutedRPC(
                ZRoutedRpc.instance.GetServerPeerID(), DespawnRpc, player.GetZDOID(), summon, server);
        }

        private static bool TryParseSaved(string saved, out ZDOID summon, out long server)
        {
            summon = ZDOID.None;
            server = 0L;
            string[] parts = saved.Split(':');
            if (parts.Length != 3 || !long.TryParse(parts[0], out long user) ||
                !uint.TryParse(parts[1], out uint id) || !long.TryParse(parts[2], out server))
            {
                Warn("Legendary Bone Tower Shield has invalid saved skeleton data; refusing to create another.");
                return false;
            }
            summon = new ZDOID(user, id);
            return true;
        }

        private static void Despawn(long sender, ZDOID playerId, ZDOID summonId, long serverId)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZDOMan.instance == null)
            {
                return;
            }
            ZDO player = ZDOMan.instance.GetZDO(playerId);
            if (player == null || player.GetOwner() != sender ||
                player.GetZDOID(Slot) != summonId || player.GetLong(Server) != serverId)
            {
                return;
            }
            ZDO summon = ZDOMan.instance.GetZDO(summonId);
            if (summon == null)
            {
                Query(sender, playerId, summonId, serverId);
                return;
            }
            if (!summon.GetBool(Flag))
            {
                Warn("Legendary Bone Tower Shield refused to despawn an unrecognized network object.");
                return;
            }
            summon.SetOwner(ZNet.GetUID());
            ZDOMan.instance.DestroyZDO(summon);
        }

        private static void Query(long sender, ZDOID playerId, ZDOID summonId, long serverId)
        {
            if (ZNet.instance == null || !ZNet.instance.IsServer() || ZDOMan.instance == null)
            {
                return;
            }
            ZDO player = ZDOMan.instance.GetZDO(playerId);
            if (player == null || player.GetOwner() != sender ||
                player.GetZDOID(Slot) != summonId || player.GetLong(Server) != serverId)
            {
                return;
            }
            if (EnemyModifierSummoner.IsConfirmedGone(summonId, serverId))
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(sender, ResultRpc, playerId, summonId);
            }
        }

        private static void Result(long sender, ZDOID playerId, ZDOID summonId)
        {
            if (ZNet.instance == null || Player.m_localPlayer == null)
            {
                return;
            }
            long serverId = ZNet.instance.IsServer() ? ZNet.GetUID() :
                (ZNet.instance.GetServerPeer() != null ? ZNet.instance.GetServerPeer().m_uid : 0L);
            Player player = Player.m_localPlayer;
            if (sender != serverId || serverId == 0L || player.GetZDOID() != playerId ||
                player.m_nview.GetZDO().GetZDOID(Slot) != summonId)
            {
                return;
            }
            player.m_customData.Remove(DataPrefix + ZNet.instance.GetWorldUID());
            player.m_customData.Remove(PendingPrefix + ZNet.instance.GetWorldUID());
            player.m_nview.GetZDO().Set(Slot, ZDOID.None);
        }

        private static void Warn(string message)
        {
            if (!warned)
            {
                warned = true;
                Jotunn.Logger.LogWarning(message);
            }
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UnequipItem))]
    internal static class LegendarySkeletonUnequipPatch
    {
        private static void Prefix(Humanoid __instance, ItemDrop.ItemData item, out bool __state)
        {
            __state = __instance == Player.m_localPlayer && item != null &&
                __instance.IsItemEquiped(item) &&
                LegendaryItemCatalog.IsItem(item, "bone_tower_shield");
        }

        private static void Postfix(Humanoid __instance, ItemDrop.ItemData item, bool __state)
        {
            if (__state && !__instance.IsItemEquiped(item))
            {
                LegendarySkeleton.OnUnequip((Player)__instance);
            }
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.BlockAttack))]
    internal static class LegendarySkeletonBlockPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo original = AccessTools.Method(typeof(HitData), nameof(HitData.BlockDamage));
            MethodInfo replacement = AccessTools.Method(typeof(LegendarySkeletonBlockPatch), nameof(BlockDamage));
            bool patched = false;
            foreach (CodeInstruction instruction in instructions)
            {
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt) &&
                    Equals(instruction.operand, original))
                {
                    var loadHumanoid = new CodeInstruction(OpCodes.Ldarg_0);
                    loadHumanoid.labels.AddRange(instruction.labels);
                    loadHumanoid.blocks.AddRange(instruction.blocks);
                    yield return loadHumanoid;
                    yield return new CodeInstruction(OpCodes.Call, replacement);
                    patched = true;
                }
                else
                {
                    yield return instruction;
                }
            }
            if (!patched)
            {
                throw new InvalidOperationException("Could not locate successful block damage for Legendary skeleton.");
            }
        }

        private static void BlockDamage(HitData hit, float damage, Humanoid humanoid)
        {
            hit.BlockDamage(damage);
            LegendarySkeleton.OnBlock(humanoid);
        }
    }

    [HarmonyPatch(typeof(Tameable), nameof(Tameable.Awake))]
    internal static class LegendarySkeletonAwakePatch
    {
        private static void Postfix(Tameable __instance)
        {
            if (LegendarySkeleton.IsSkeleton(__instance.GetComponent<Character>()))
            {
                LegendarySkeleton.Configure(__instance);
            }
        }
    }

    [HarmonyPatch(typeof(TimedDestruction), nameof(TimedDestruction.DestroyNow))]
    internal static class LegendarySkeletonLifetimePatch
    {
        private static bool Prefix(TimedDestruction __instance)
        {
            return !LegendarySkeleton.IsSkeleton(__instance.GetComponent<Character>());
        }
    }
}
