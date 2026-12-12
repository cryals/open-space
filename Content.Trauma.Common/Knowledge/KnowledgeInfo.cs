// SPDX-License-Identifier: AGPL-3.0-or-later


namespace Content.Trauma.Common.Knowledge;

[Serializable, NetSerializable]
// Arcane-Edit-Start
public record struct KnowledgeInfo(string Name, string Desc, Color Color, SpriteSpecifier? Sprite, int LearnedLevel, int NetLevel, int CurrentExp, int ExpCost, string Id,
    int RoleBonus = 0, int AntagBonus = 0, int ChipBonus = 0, int EquipmentBonus = 0, int MaxLevel = 5);
// Arcane-Edit-End
