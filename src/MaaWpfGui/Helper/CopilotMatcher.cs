// <copyright file="CopilotMatcher.cs" company="MaaAssistantArknights">
// Part of the MaaWpfGui project, maintained by the MaaAssistantArknights team (Maa Team)
// Copyright (C) 2021-2026 MaaAssistantArknights Contributors
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License v3.0 only as published by
// the Free Software Foundation, either version 3 of the License, or
// any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY
// </copyright>

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using MaaWpfGui.Models;
using MaaWpfGui.Models.Copilot;

namespace MaaWpfGui.Helper;

/// <summary>
/// 判断玩家的干员能否满足一份作业的编队要求，规则与 Core 的 OperBoxDataConfig::can_match 一致。
/// </summary>
public static class CopilotMatcher
{
    // 模组编号 1~5 对应的一图流模组分支：χ、γ、α、Δ、β
    private const string ModuleTypes = "XYADB";

    /// <summary>
    /// 由技能、技能等级和模组推出的最低精英化等级。
    /// </summary>
    /// <param name="oper">作业中的干员</param>
    /// <returns>精英化等级（0~2）</returns>
    public static int GetImpliedElite(CopilotModel.Oper oper)
    {
        int skillLevelElite = oper.Requirements?.SkillLevel switch {
            <= 4 => 0,
            <= 7 => 1,
            <= 10 => 2,
            _ => 0,
        };
        int moduleElite = oper.Requirements?.Module > 0 ? 2 : 0;
        return Math.Max(oper.Skill - 1, Math.Max(skillLevelElite, moduleElite));
    }

    /// <summary>
    /// 为每个编队位置分配一名不重复的干员，返回无法填上的位置。
    /// </summary>
    /// <param name="copilot">作业</param>
    /// <param name="box">已拥有的干员，以基准名为键</param>
    /// <param name="ignoreRequirements">是否只检查精英化等级</param>
    /// <returns>无法填上的干员名或群组名</returns>
    public static List<string> FindUnfilledSlots(CopilotModel copilot, IReadOnlyDictionary<string, OperBoxData.OperData> box, bool ignoreRequirements)
    {
        var slots = copilot.Opers.Select(oper => (oper.Name, Opers: new List<CopilotModel.Oper> { oper }))
            .Concat(copilot.Groups.Select(group => (group.Name, group.Opers)))
            .ToList();
        var usable = slots.Select(slot => slot.Opers
            .Select(oper => (Oper: oper, Name: DataHelper.GetCharacterByNameOrAlias(oper.Name)?.Name ?? oper.Name))
            .Where(i => box.TryGetValue(i.Name, out var owned) && MeetsRequirements(i.Oper, owned, ignoreRequirements))
            .Select(i => i.Name)
            .ToList()).ToList();
        var slotByOper = new Dictionary<string, int>();
        return [.. Enumerable.Range(0, slots.Count).Where(i => !TryFill(i, [])).Select(i => slots[i].Name)];

        // 匈牙利算法：干员已被占用时，尝试让占用它的位置换人
        bool TryFill(int slot, HashSet<string> visited)
        {
            foreach (var name in usable[slot])
            {
                if (visited.Add(name) && (!slotByOper.TryGetValue(name, out var other) || TryFill(other, visited)))
                {
                    slotByOper[name] = slot;
                    return true;
                }
            }

            return false;
        }
    }

    private static bool MeetsRequirements(CopilotModel.Oper oper, OperBoxData.OperData owned, bool ignoreRequirements)
    {
        var req = oper.Requirements;
        int elite = Math.Max(req?.Elite ?? 0, GetImpliedElite(oper));
        if (owned.Elite < elite)
        {
            return false;
        }

        if (ignoreRequirements)
        {
            return true;
        }

        if (owned.Elite == elite && owned.Level < (req?.Level ?? 0))
        {
            return false;
        }

        // 本地识别的数据没有专精和模组，此时不检查，由编队时的 Core 判断
        if (oper.Skill > 0 && owned.Skills is { } skills
            && (skills.Count < oper.Skill || (owned.MainSkillLevel ?? 0) + skills[oper.Skill - 1].Level < (req?.SkillLevel ?? 0)))
        {
            return false;
        }

        return req?.Module is not (>= 1 and <= 5) || owned.Equips is not { } equips
            || equips.Any(equip => equip.Type == ModuleTypes[req.Module - 1].ToString() && equip.Level > 0);
    }
}
