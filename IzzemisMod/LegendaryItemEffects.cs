using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Runecarved
{
    internal static class LegendaryItemEffects
    {
        internal const string ShieldName = "Runecarved_LegendaryLeatherShield";
        private const string PowerPrefix = "Runecarved_LegendaryPower_";
        private const float ShieldRecharge = 30f;
        private static readonly string[] Powers =
        {
            "GP_Eikthyr", "GP_TheElder", "GP_Bonemass", "GP_Moder",
            "GP_Yagluth", "GP_Queen", "GP_Fader"
        };
        private static readonly string[] SwampTrinkets =
        {
            "TrinketIronHealth", "TrinketIronStamina"
        };
        private static readonly AccessTools.FieldRef<StatusEffect, int> NameHash =
            AccessTools.FieldRefAccess<StatusEffect, int>("m_nameHash");
        private static readonly ConditionalWeakTable<Player, State> States =
            new ConditionalWeakTable<Player, State>();
        private static readonly Dictionary<string, StatusEffect> PowerPrototypes =
            new Dictionary<string, StatusEffect>();
        private static readonly HashSet<string> ReportedErrors = new HashSet<string>();
        private static SE_Shield shieldPrototype;

        private sealed class State
        {
            public ItemDrop.ItemData Leather;
            public float ShieldTimer;
            public bool ShieldCharged;
            public bool ShieldWasActive;
            public int PowerHash;
        }

        internal static string RollForsakenPower()
        {
            foreach (string power in Powers)
            {
                if (ObjectDB.instance == null ||
                    ObjectDB.instance.GetStatusEffect(power.GetStableHashCode()) == null)
                {
                    LogOnce("Missing Forsaken power status effect: " + power);
                    return null;
                }
            }

            return Powers[UnityEngine.Random.Range(0, Powers.Length)];
        }

        internal static string GetPowerName(string id)
        {
            switch (id)
            {
                case "GP_Eikthyr": return "Eikthyr";
                case "GP_TheElder": return "The Elder";
                case "GP_Bonemass": return "Bonemass";
                case "GP_Moder": return "Moder";
                case "GP_Yagluth": return "Yagluth";
                case "GP_Queen": return "The Queen";
                case "GP_Fader": return "Fader";
                default: return id;
            }
        }

        internal static void Update(Player player, float dt)
        {
            State state = States.GetValue(player, _ => new State());
            SEMan effects = player.GetSEMan();
            ItemDrop.ItemData chest = player.m_chestItem;
            bool alive = !player.IsDead();
            UpdatePower(effects, state, alive ? chest : null);
            UpdateShield(effects, state,
                alive && LegendaryItemCatalog.IsItem(chest, "leather_tunic") ? chest : null, dt);
            LegendarySkeleton.UpdatePending(player);
        }

        private static void UpdatePower(SEMan effects, State state, ItemDrop.ItemData item)
        {
            string powerId = null;
            if (LegendaryItemCatalog.IsItem(item, "rag_tunic") &&
                ItemModifierDataStore.TryLoad(item, out ItemModifierData data))
            {
                powerId = data.LegendaryPowerId;
                if (string.IsNullOrEmpty(powerId))
                {
                    LogOnce("Legendary Rag Tunic is missing its saved Forsaken power.");
                }
            }

            int desiredHash = string.IsNullOrEmpty(powerId) ? 0 : (PowerPrefix + powerId).GetStableHashCode();
            if (state.PowerHash != 0 && state.PowerHash != desiredHash)
            {
                effects.RemoveStatusEffect(state.PowerHash, true);
                state.PowerHash = 0;
            }

            if (desiredHash == 0)
            {
                return;
            }

            state.PowerHash = desiredHash;
            if (effects.GetStatusEffect(powerId.GetStableHashCode()) != null)
            {
                effects.RemoveStatusEffect(desiredHash, true);
                return;
            }

            if (effects.GetStatusEffect(desiredHash) != null)
            {
                return;
            }

            if (!PowerPrototypes.TryGetValue(powerId, out StatusEffect prototype))
            {
                if (Array.IndexOf(Powers, powerId) < 0 || ObjectDB.instance == null)
                {
                    LogOnce("Invalid saved Legendary Forsaken power: " + powerId);
                    return;
                }

                StatusEffect source = ObjectDB.instance.GetStatusEffect(powerId.GetStableHashCode());
                if (source == null)
                {
                    LogOnce("Missing Forsaken power status effect: " + powerId);
                    return;
                }

                prototype = UnityEngine.Object.Instantiate(source);
                prototype.name = PowerPrefix + powerId;
                NameHash(prototype) = 0;
                prototype.m_ttl = 0f;
                PowerPrototypes.Add(powerId, prototype);
            }

            if (effects.AddStatusEffect(prototype) == null)
            {
                LogOnce("Could not apply Legendary Forsaken power: " + powerId);
            }
        }

        private static void UpdateShield(SEMan effects, State state, ItemDrop.ItemData item, float dt)
        {
            int shieldHash = ShieldName.GetStableHashCode();
            SE_Shield shield = effects.GetStatusEffect(shieldHash) as SE_Shield;
            if (!ReferenceEquals(state.Leather, item))
            {
                if (shield != null)
                {
                    effects.RemoveStatusEffect(shield, true);
                    shield = null;
                }
                state.Leather = item;
                state.ShieldTimer = ShieldRecharge;
                state.ShieldCharged = false;
                state.ShieldWasActive = false;
            }

            if (item == null)
            {
                return;
            }

            if (shield != null && shield.m_damage >= shield.m_totalAbsorbDamage)
            {
                effects.RemoveStatusEffect(shield, true);
                shield = null;
            }

            if (state.ShieldWasActive && shield == null)
            {
                state.ShieldCharged = false;
                state.ShieldTimer = ShieldRecharge;
            }
            state.ShieldWasActive = shield != null;

            bool otherShield = false;
            foreach (StatusEffect effect in effects.GetStatusEffects())
            {
                if (effect is SE_Shield && effect.name != ShieldName)
                {
                    otherShield = true;
                    break;
                }
            }

            if (shield != null && otherShield)
            {
                effects.RemoveStatusEffect(shield, true);
                state.ShieldWasActive = false;
                state.ShieldCharged = true;
                shield = null;
            }

            if (!state.ShieldCharged)
            {
                state.ShieldTimer = Mathf.Max(0f, state.ShieldTimer - dt);
                state.ShieldCharged = state.ShieldTimer <= 0f;
            }

            if (!state.ShieldCharged || shield != null || otherShield || !EnsureShieldPrototype())
            {
                return;
            }

            shield = effects.AddStatusEffect(shieldPrototype) as SE_Shield;
            if (shield == null)
            {
                LogOnce("Could not apply the Legendary Leather Tunic shield.");
                return;
            }
            state.ShieldWasActive = true;
        }

        private static bool EnsureShieldPrototype()
        {
            if (shieldPrototype != null)
            {
                return true;
            }

            SE_Shield source = ObjectDB.instance != null
                ? ObjectDB.instance.GetStatusEffect("GoblinShaman_shield".GetStableHashCode()) as SE_Shield
                : null;
            if (source == null)
            {
                LogOnce("Legendary Leather Tunic shield status effect is unavailable.");
                return false;
            }

            shieldPrototype = UnityEngine.Object.Instantiate(source);
            shieldPrototype.name = ShieldName;
            NameHash(shieldPrototype) = 0;
            shieldPrototype.m_ttl = 0f;
            shieldPrototype.m_ttlPerItemLevel = 0;
            shieldPrototype.m_absorbDamage = 1f;
            shieldPrototype.m_absorbDamageWorldLevel = 0f;
            shieldPrototype.m_absorbDamagePerSkillLevel = 0f;
            shieldPrototype.m_levelUpSkillOnBreak = Skills.SkillType.None;
            return true;
        }

        internal static void TriggerSwampTrinket(Player player, StatusEffect triggered)
        {
            ItemDrop.ItemData trinket = player.m_trinketItem;
            if (!LegendaryItemCatalog.IsItem(player.m_shoulderItem, "deer_hide_cape") ||
                trinket == null || !trinket.m_equipped || trinket.m_shared.m_fullAdrenalineSE == null ||
                triggered.NameHash() != trinket.m_shared.m_fullAdrenalineSE.NameHash())
            {
                return;
            }

            var choices = new List<StatusEffect>();
            foreach (string prefabName in SwampTrinkets)
            {
                GameObject prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefabName) : null;
                ItemDrop drop = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                StatusEffect bonus = drop != null ? drop.m_itemData.m_shared.m_fullAdrenalineSE : null;
                if (bonus == null)
                {
                    LogOnce("Swamp trinket effect is unavailable: " + prefabName);
                    return;
                }
                if (bonus.NameHash() != triggered.NameHash())
                {
                    choices.Add(bonus);
                }
            }

            if (choices.Count == 0)
            {
                LogOnce("No other swamp trinket effect is available.");
                return;
            }
            player.GetSEMan().AddStatusEffect(choices[UnityEngine.Random.Range(0, choices.Count)], true);
        }

        private static void LogOnce(string message)
        {
            if (ReportedErrors.Add(message))
            {
                Jotunn.Logger.LogError(message);
            }
        }
    }

    [HarmonyPatch(typeof(SE_Shield), nameof(SE_Shield.OnDamaged))]
    internal static class LegendaryShieldDamagePatch
    {
        private static bool Prefix(SE_Shield __instance)
        {
            return __instance.name != LegendaryItemEffects.ShieldName ||
                __instance.m_damage < __instance.m_totalAbsorbDamage;
        }
    }

    [HarmonyPatch(typeof(SEMan), nameof(SEMan.Update))]
    internal static class LegendaryEquipmentUpdatePatch
    {
        private static readonly AccessTools.FieldRef<SEMan, Character> Owner =
            AccessTools.FieldRefAccess<SEMan, Character>("m_character");

        private static void Postfix(SEMan __instance, float dt)
        {
            if (Owner(__instance) is Player player && player == Player.m_localPlayer)
            {
                LegendaryItemEffects.Update(player, dt);
            }
        }
    }

    [HarmonyPatch(typeof(Player), nameof(Player.AddAdrenaline))]
    internal static class LegendaryTrinketContextPatch
    {
        internal static Player Current;
        internal static bool Triggered;
        private static bool applyingBonus;

        private struct State
        {
            public Player Previous;
            public bool Triggered;
        }

        private static void Prefix(Player __instance, out State __state)
        {
            __state = new State { Previous = Current, Triggered = Triggered };
            Current = !applyingBonus && __instance == Player.m_localPlayer ? __instance : null;
            Triggered = false;
        }

        private static void Postfix(Player __instance)
        {
            if (Current != __instance || !Triggered)
            {
                return;
            }

            ItemDrop.ItemData trinket = __instance.m_trinketItem;
            if (trinket == null || trinket.m_shared.m_fullAdrenalineSE == null)
            {
                return;
            }

            applyingBonus = true;
            try
            {
                LegendaryItemEffects.TriggerSwampTrinket(__instance, trinket.m_shared.m_fullAdrenalineSE);
            }
            finally
            {
                applyingBonus = false;
            }
        }

        private static Exception Finalizer(Exception __exception, State __state)
        {
            Current = __state.Previous;
            Triggered = __state.Triggered;
            return __exception;
        }

        internal static void OnEffect(StatusEffect effect)
        {
            if (Current == null || Triggered || effect == null)
            {
                return;
            }
            ItemDrop.ItemData trinket = Current.m_trinketItem;
            if (trinket == null || trinket.m_shared.m_fullAdrenalineSE == null ||
                effect.NameHash() != trinket.m_shared.m_fullAdrenalineSE.NameHash())
            {
                return;
            }
            Triggered = true;
        }
    }

    [HarmonyPatch(typeof(SEMan), nameof(SEMan.AddStatusEffect),
        new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) })]
    internal static class LegendaryTrinketAddPatch
    {
        private static void Postfix(StatusEffect __result)
        {
            LegendaryTrinketContextPatch.OnEffect(__result);
        }
    }

    [HarmonyPatch(typeof(StatusEffect), nameof(StatusEffect.ResetTime))]
    internal static class LegendaryTrinketResetPatch
    {
        private static void Postfix(StatusEffect __instance)
        {
            LegendaryTrinketContextPatch.OnEffect(__instance);
        }
    }
}
