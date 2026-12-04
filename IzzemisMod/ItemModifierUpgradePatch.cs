using System;
using System.Collections.Generic;
using HarmonyLib;

namespace Runecarved
{
    [HarmonyPatch(
        typeof(InventoryGui),
        nameof(InventoryGui.DoCrafting),
        new[] { typeof(Player) })]
    internal static class ItemModifierUpgradePatch
    {
        private sealed class State
        {
            public Player Player;
            public Recipe Recipe;
            public ItemDrop.ItemData UpgradeItem;
            public int UpgradeQuality;
            public int UpgradeVariant;
            public List<ItemDrop.ItemData> ExistingItems;
            public Dictionary<ItemDrop.ItemData, ItemModifierData> IngredientData;
        }

        private static void Prefix(InventoryGui __instance, Player player, out State __state)
        {
            __state = null;
            Recipe recipe = __instance.m_craftRecipe;
            if (player == null || recipe == null || recipe.m_item == null)
            {
                return;
            }

            var state = new State
            {
                Player = player,
                Recipe = recipe,
                UpgradeItem = __instance.m_craftUpgradeItem,
                ExistingItems = new List<ItemDrop.ItemData>(player.GetInventory().GetAllItems()),
                IngredientData = new Dictionary<ItemDrop.ItemData, ItemModifierData>()
            };

            if (state.UpgradeItem != null)
            {
                if (!ItemModifierDataStore.TryLoad(state.UpgradeItem, out ItemModifierData data))
                {
                    return;
                }

                state.UpgradeQuality = state.UpgradeItem.m_quality;
                state.UpgradeVariant = state.UpgradeItem.m_variant;
                state.IngredientData.Add(state.UpgradeItem, data);
            }
            else
            {
                if (!IsWeapon(recipe.m_item.m_itemData) || recipe.m_resources == null)
                {
                    return;
                }

                foreach (ItemDrop.ItemData item in state.ExistingItems)
                {
                    if (item.m_shared.m_maxStackSize == 1 &&
                        IsWeapon(item) &&
                        IsRecipeIngredient(recipe, item) &&
                        ItemModifierDataStore.TryLoad(item, out ItemModifierData data))
                    {
                        state.IngredientData.Add(item, data);
                    }
                }

                if (state.IngredientData.Count == 0)
                {
                    return;
                }
            }

            __state = state;
        }

        private static void Postfix(State __state)
        {
            if (__state == null)
            {
                return;
            }

            List<ItemDrop.ItemData> items = __state.Player.GetInventory().GetAllItems();
            ItemModifierData consumedData = null;
            foreach (KeyValuePair<ItemDrop.ItemData, ItemModifierData> ingredient in __state.IngredientData)
            {
                if (!ContainsReference(items, ingredient.Key))
                {
                    if (consumedData != null)
                    {
                        Jotunn.Logger.LogWarning("Multiple modified weapons were consumed in one recipe; modifier data was not transferred.");
                        return;
                    }

                    consumedData = ingredient.Value;
                }
            }

            if (consumedData == null)
            {
                return;
            }

            ItemDrop.ItemData result = null;
            foreach (ItemDrop.ItemData item in items)
            {
                if (ContainsReference(__state.ExistingItems, item) ||
                    item.m_shared.m_name != __state.Recipe.m_item.m_itemData.m_shared.m_name)
                {
                    continue;
                }

                if (__state.UpgradeItem != null &&
                    (item.m_quality == __state.UpgradeQuality ||
                     item.m_variant != __state.UpgradeVariant))
                {
                    continue;
                }

                if (result != null)
                {
                    Jotunn.Logger.LogWarning("Multiple crafting results matched a consumed modified weapon; modifier data was not transferred.");
                    return;
                }

                result = item;
            }

            if (result == null)
            {
                Jotunn.Logger.LogWarning("Could not find the crafting result for a consumed modified weapon.");
                return;
            }

            ItemModifierDataStore.Save(result, consumedData);
        }

        private static bool IsWeapon(ItemDrop.ItemData item)
        {
            return ModifierCatalog.TryGetItemCategory(item, out ModifierItemCategory category) &&
                (category == ModifierItemCategory.Weapon ||
                 category == ModifierItemCategory.Bow ||
                 category == ModifierItemCategory.Crossbow ||
                 category == ModifierItemCategory.MagicWeapon);
        }

        private static bool IsRecipeIngredient(Recipe recipe, ItemDrop.ItemData item)
        {
            foreach (Piece.Requirement requirement in recipe.m_resources)
            {
                if (requirement.m_resItem != null &&
                    requirement.m_resItem.m_itemData.m_shared.m_name == item.m_shared.m_name)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool ContainsReference(List<ItemDrop.ItemData> items, ItemDrop.ItemData target)
        {
            foreach (ItemDrop.ItemData item in items)
            {
                if (ReferenceEquals(item, target))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
