# Mirrored flag and Harvest enchantments in the Item Creator

**Why:** the Horticrafting station refuses mirrored items, and the Item Creator could not take the state off. It also
refused any item with a Harvest quality enchantment, so the enchantment had to be removed before the item could be edited.

**Goals**
- Free mode has a `Mirrored: yes/no` button beside Vestigial and Foulborn. Edit reads the held item's state, Generate
  writes the button's, also for a unique that is mirrored by definition.
- Free mode takes the Harvest quality enchantments (`HarvestAlternate*`): as an enchantment only, at their own values,
  one an item.

**Non-goals:** Harvest crafting on mirrored items (LocalExile and the client refuse it); any other scaling stat.

**Approaches**
- *Chosen:* a flag button plus a narrow exception, as Crucible modifiers have. Small, and the overflow guards stay.
- Letting Harvest craft mirrored items: needs LocalExile changes, and the client has its own check.
- Dropping the scaling-stat refusal: free values multiplied by quality could overflow the Gateway's stat totals.

**Layout:** the flag row holds Vestigial, Foulborn and Mirrored. Sockets moves one row down, beside Reset and Refresh.

**Plan** (each step test first)
1. `FoulbornProtocol.IsHarvestEnchant(FbModInfo)`; `FoulbornRules.CheckFree` accepts it under the limits above; the
   draft limits typed values to the enchantment's range.
2. `FoulbornDraft.Mirrored` over `States`; the button in `gen_ui.py`, `ItemPreviewPanel`, `FoulbornCreatorTab`;
   `FoulbornGameCatalog.MirroredOf` for a definition-mirrored unique being edited.
3. README, version 2.21.0, all test suites.
