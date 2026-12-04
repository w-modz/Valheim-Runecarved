using System;
using System.Collections.Generic;

namespace Runecarved
{
    internal sealed class LegendaryItemDefinition
    {
        public string Id { get; }
        public string PrefabName { get; }
        public string DisplayName { get; }
        public string UniqueEffectDescription { get; }
        public IReadOnlyList<string> GenericModifierIds { get; }

        public LegendaryItemDefinition(
            string id, string prefabName, string displayName,
            string uniqueEffectDescription, params string[] genericModifierIds)
        {
            Id = id;
            PrefabName = prefabName;
            DisplayName = displayName;
            UniqueEffectDescription = uniqueEffectDescription;
            GenericModifierIds = Array.AsReadOnly(genericModifierIds);
        }
    }

    internal static class LegendaryItemCatalog
    {
        private static readonly LegendaryItemDefinition[] Definitions =
        {
            // Meadows
            new LegendaryItemDefinition(
                "rag_tunic", "ArmorRagsChest", "Legendary Rag Tunic",
                "Grants a permanent random Forsaken power while equipped",
                "health_regen", "stamina_regen", "eitr_regen"),
            new LegendaryItemDefinition(
                "leather_tunic", "ArmorLeatherChest", "Legendary Leather Tunic",
                "Gains a 1 HP shield 30 seconds after equipping or its last shield breaks", "armour_movespeed"),
            new LegendaryItemDefinition(
                "deer_hide_cape", "CapeDeerHide", "Legendary Deer Hide Cape",
                "Triggering a trinket also activates a random other swamp trinket", "adrenaline_on_hit"),

            // Black Forest
            new LegendaryItemDefinition(
                "troll_hide_cape", "CapeTrollHide", "Legendary Troll Hide Cape",
                "Multiplies weapon backstab bonus by 1.5", "skill_sneak"),
            new LegendaryItemDefinition(
                "headdress_of_the_bear", "HelmetBerserkerHood", "Legendary Headdress of the Bear",
                "Converts total armour into maximum health and stamina", "armour_movespeed"),
            new LegendaryItemDefinition(
                "bone_tower_shield", "ShieldBoneTower", "Legendary Bone Tower Shield",
                "Successful blocks have a 20% chance to summon one friendly skeleton; unequipping dismisses it", "movement_penalty"),
            new LegendaryItemDefinition(
                "paws_of_the_bear", "FistBjornClaw", "Legendary Paws of the Bear",
                "Attacks deal bonus blunt damage equal to 20% of maximum health", "adrenaline_gain")
        };

        public static List<string> GetCommandOptions()
        {
            var options = new List<string>();
            foreach (LegendaryItemDefinition definition in Definitions)
            {
                options.Add(definition.Id);
            }

            return options;
        }

        public static bool TryGet(string id, out LegendaryItemDefinition definition)
        {
            foreach (LegendaryItemDefinition candidate in Definitions)
            {
                if (string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    definition = candidate;
                    return true;
                }
            }

            definition = null;
            return false;
        }

        public static bool TryGetForItem(
            ItemDrop.ItemData item, ItemModifierData data, out LegendaryItemDefinition definition)
        {
            definition = null;
            if (item == null || data == null || data.RarityId != "legendary" ||
                !TryGet(data.LegendaryId, out LegendaryItemDefinition candidate) ||
                item.m_dropPrefab == null || item.m_dropPrefab.name != candidate.PrefabName)
            {
                return false;
            }

            definition = candidate;
            return true;
        }

        public static bool IsItem(ItemDrop.ItemData item, string id)
        {
            return item != null &&
                ItemModifierDataStore.TryGetRarityId(item, out string rarityId) &&
                rarityId == "legendary" &&
                ItemModifierDataStore.TryLoad(item, out ItemModifierData data) &&
                TryGetForItem(item, data, out LegendaryItemDefinition definition) &&
                definition.Id == id;
        }

        public static int GetModifierLimit(
            ItemDrop.ItemData item, ItemModifierData data, ItemRarityDefinition rarity)
        {
            return TryGetForItem(item, data, out LegendaryItemDefinition definition)
                ? definition.GenericModifierIds.Count
                : rarity.MaxModifiers;
        }
    }
}
