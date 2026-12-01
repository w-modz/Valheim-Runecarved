using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Runecarved
{
    // Stores one modifier's identifier and rolled value on an item.
    [Serializable]
    public sealed class ModifierRoll
    {
        // Stable modifier identifier used to look up its definition.
        public string Id;

        // Rolled value interpreted by the modifier definition.
        public float Value;
    }

    // Serializable per-instance metadata, including rarity and modifier rolls.
    [Serializable]
    public sealed class ItemModifierData
    {
        // Version of this saved data format, not the item's rarity.
        public int Version = 1;

        // Identifier of the item's rarity, such as "rare".
        public string RarityId;

        // Identifies the legendary definition separately from its generic modifier rolls
        public string LegendaryId;

        // Per-item Forsaken power for the Legendary Rag Tunic
        public string LegendaryPowerId;

        // The modifiers rolled for this specific item instance.
        public ModifierRoll[] Modifiers = new ModifierRoll[0];

        // Set once a Rune of Hel has been used; blocks most further rune modification.
        public bool HelTouched;
    }

    // Reads and writes item metadata in an item's custom data dictionary.
    internal static class ItemModifierDataStore
    {
        // Keep this stable so existing item metadata survives the mod identity rename.
        private const string CustomDataPrefix = "com.izzemi.myfirstmod.variant";
        private const string LegacyCustomDataKey = CustomDataPrefix;
        private const string VersionKey = CustomDataPrefix + ".version";
        private const string RarityKey = CustomDataPrefix + ".rarity";
        private const string LegendaryKey = CustomDataPrefix + ".legendary";
        private const string LegendaryPowerKey = CustomDataPrefix + ".legendary_power";
        private const string HelKey = CustomDataPrefix + ".hel";
        private const string ModifierKeyPrefix = CustomDataPrefix + ".modifier.";

        public static bool TryGetRarityId(ItemDrop.ItemData item, out string rarityId)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            rarityId = null;
            if (item.m_customData == null)
            {
                return false;
            }

            if (item.m_customData.TryGetValue(RarityKey, out rarityId))
            {
                return !string.IsNullOrWhiteSpace(rarityId);
            }

            if (!TryLoad(item, out ItemModifierData data) ||
                string.IsNullOrWhiteSpace(data.RarityId))
            {
                return false;
            }

            rarityId = data.RarityId;
            return true;
        }

        public static void Clear(ItemDrop.ItemData item)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (item.m_customData == null)
            {
                return;
            }

            var keysToRemove = new List<string>();
            foreach (string key in item.m_customData.Keys)
            {
                if (key == LegacyCustomDataKey ||
                    key.StartsWith(CustomDataPrefix + ".", StringComparison.Ordinal))
                {
                    keysToRemove.Add(key);
                }
            }

            foreach (string key in keysToRemove)
            {
                item.m_customData.Remove(key);
            }
        }

        // Reads current-format values directly, falling back to legacy JSON when needed
        public static bool TryGetModifierValue(ItemDrop.ItemData item, string modifierId, out float value)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            value = 0f;
            if (item.m_customData == null)
            {
                return false;
            }

            if (!item.m_customData.TryGetValue(ModifierKeyPrefix + modifierId, out string storedValue))
            {
                if (!item.m_customData.ContainsKey(VersionKey) &&
                    !item.m_customData.ContainsKey(RarityKey) &&
                    item.m_customData.ContainsKey(LegacyCustomDataKey) &&
                    TryLoad(item, out ItemModifierData legacyData) &&
                    legacyData.Modifiers != null)
                {
                    foreach (ModifierRoll modifier in legacyData.Modifiers)
                    {
                        if (modifier != null && modifier.Id == modifierId)
                        {
                            value = modifier.Value;
                            return true;
                        }
                    }
                }

                return false;
            }

            if (float.TryParse(storedValue, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return true;
            }

            Jotunn.Logger.LogError(
                $"Invalid saved value '{storedValue}' for variant modifier '{modifierId}'.");
            return false;
        }

        // Stores variant metadata as separate persistent item custom-data entries.
        public static void Save(ItemDrop.ItemData item, ItemModifierData data)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (item.m_customData == null)
            {
                item.m_customData = new Dictionary<string, string>();
            }

            var keysToRemove = new List<string>();
            foreach (string key in item.m_customData.Keys)
            {
                if (key == LegacyCustomDataKey || key.StartsWith(CustomDataPrefix + ".", StringComparison.Ordinal))
                {
                    keysToRemove.Add(key);
                }
            }

            foreach (string key in keysToRemove)
            {
                item.m_customData.Remove(key);
            }

            item.m_customData[VersionKey] = data.Version.ToString(CultureInfo.InvariantCulture);
            item.m_customData[RarityKey] = data.RarityId ?? string.Empty;
            if (!string.IsNullOrEmpty(data.LegendaryId))
            {
                item.m_customData[LegendaryKey] = data.LegendaryId;
            }
            if (!string.IsNullOrEmpty(data.LegendaryPowerId))
            {
                item.m_customData[LegendaryPowerKey] = data.LegendaryPowerId;
            }
            if (data.HelTouched)
            {
                item.m_customData[HelKey] = "1";
            }

            if (data.Modifiers == null)
            {
                return;
            }

            foreach (ModifierRoll modifier in data.Modifiers)
            {
                if (modifier == null || string.IsNullOrEmpty(modifier.Id))
                {
                    continue;
                }

                item.m_customData[ModifierKeyPrefix + modifier.Id] =
                    modifier.Value.ToString("R", CultureInfo.InvariantCulture);
            }
        }

        // Loads variant metadata, supporting the previous JSON format for existing items.
        public static bool TryLoad(ItemDrop.ItemData item, out ItemModifierData data)
        {
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }

            data = null;
            if (item.m_customData == null)
            {
                return false;
            }

            if (item.m_customData.TryGetValue(LegacyCustomDataKey, out string json))
            {
                data = JsonUtility.FromJson<ItemModifierData>(json);
            }

            if (data == null &&
                !item.m_customData.ContainsKey(VersionKey) &&
                !item.m_customData.ContainsKey(RarityKey))
            {
                return false;
            }

            if (data != null &&
                !item.m_customData.ContainsKey(VersionKey) &&
                !item.m_customData.ContainsKey(RarityKey))
            {
                return true;
            }

            data = data ?? new ItemModifierData();
            if (item.m_customData.TryGetValue(VersionKey, out string version) &&
                int.TryParse(version, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedVersion))
            {
                data.Version = parsedVersion;
            }

            if (item.m_customData.TryGetValue(RarityKey, out string rarity))
            {
                data.RarityId = rarity;
            }

            if (item.m_customData.TryGetValue(LegendaryKey, out string legendaryId))
            {
                data.LegendaryId = legendaryId;
            }

            if (item.m_customData.TryGetValue(LegendaryPowerKey, out string legendaryPowerId))
            {
                data.LegendaryPowerId = legendaryPowerId;
            }

            data.HelTouched = item.m_customData.ContainsKey(HelKey);

            var modifiers = new List<ModifierRoll>();
            var invalidModifierKeys = new List<string>();
            foreach (KeyValuePair<string, string> entry in item.m_customData)
            {
                if (!entry.Key.StartsWith(ModifierKeyPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                string modifierId = entry.Key.Substring(ModifierKeyPrefix.Length);
                if (float.TryParse(entry.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float value))
                {
                    modifiers.Add(new ModifierRoll { Id = modifierId, Value = value });
                }
                else
                {
                    Jotunn.Logger.LogError(
                        $"Invalid saved value '{entry.Value}' for variant modifier '{modifierId}'.");
                    invalidModifierKeys.Add(entry.Key);
                }
            }

            foreach (string key in invalidModifierKeys)
            {
                item.m_customData.Remove(key);
            }

            data.Modifiers = modifiers.ToArray();
            return true;
        }
    }
}
