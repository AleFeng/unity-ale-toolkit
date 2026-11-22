using System;
using System.Collections.Generic;
using Ale.Condition;
using Ale.Effect;
using Ale.Toolkit.Runtime;

namespace Ale.Quest
{
    /// <summary>任务状态。只会按 Locked → Available → Active → Completed → TurnedIn 前进；回退只能经 <see cref="QuestRuntimeManager.SetState"/> 强制。</summary>
    public enum EQuestState
    {
        Locked    = 0,
        Available = 1,
        Active    = 2,
        Completed = 3,
        TurnedIn  = 4,
    }

    /// <summary>任务效果的阶段（<see cref="EffectGroup.phase"/> 的取值）：进入对应状态时执行该阶段的效果组。</summary>
    public static class QuestPhases
    {
        /// <summary>接取（进入 Active）。</summary>
        public const string OnAccept = "onAccept";

        /// <summary>完成（进入 Completed）。</summary>
        public const string OnComplete = "onComplete";

        /// <summary>交付（进入 TurnedIn）。</summary>
        public const string OnTurnIn = "onTurnIn";

        /// <summary>全部阶段（编辑器下拉用）。</summary>
        public static readonly string[] All = { OnAccept, OnComplete, OnTurnIn };
    }

    /// <summary>任务目标。</summary>
    [Serializable]
    public class QuestObjective
    {
        /// <summary>目标 id（任务内唯一）。</summary>
        public string id;

        /// <summary>目标描述。</summary>
        public TextValue displayText = new TextValue();

        /// <summary>
        /// 达成判定。布尔型（<see cref="requiredCount"/> ≤ 1）：任务进行中求值通过即达成（是否回退看 <see cref="QuestDefinition.persistent"/>）；
        /// 计数型：上报 <see cref="counterKey"/> 时求值，通过才计这一次（空 = 都算）。
        /// </summary>
        public ConditionExpression completeCondition = new ConditionExpression();

        /// <summary>1 = 布尔型；&gt;1 = 计数型，计满即达成。</summary>
        public int requiredCount = 1;

        /// <summary>计数型的计数来源键（<see cref="QuestRuntimeManager.ReportCounter"/> 按它累加）。</summary>
        public string counterKey;

        /// <summary>可选目标：不参与完成判定。</summary>
        public bool optional;

        /// <summary>是否计数型。</summary>
        public bool IsCounter => requiredCount > 1;

        /// <summary>达成所需的计数（布尔型为 1）。</summary>
        public int Required => Math.Max(1, requiredCount);

        public QuestObjective Clone() => new QuestObjective
        {
            id                = id,
            displayText       = displayText != null ? displayText.Clone() : new TextValue(),
            completeCondition = completeCondition != null ? completeCondition.Clone() : new ConditionExpression(),
            requiredCount     = requiredCount,
            counterKey        = counterKey,
            optional          = optional,
        };
    }

    /// <summary>任务定义（字段按设计 §08 2.1）。</summary>
    [Serializable]
    public class QuestDefinition : AttributeOwner
    {
        /// <summary>唯一键。</summary>
        public string id;

        /// <summary>来源模板名（<see cref="QuestTemplate"/>，带自定义字段 schema）。</summary>
        public string templateRef;

        /// <summary>分组标签 id（<see cref="QuestGroupTag"/>，如主线 / 支线 / 日常 / 引导）。</summary>
        public string groupTagRef;

        /// <summary>任务名。</summary>
        public TextValue displayText = new TextValue();

        /// <summary>任务描述。</summary>
        public TextValue descriptionText = new TextValue();

        /// <summary>图标（Sprite）。</summary>
        public AttributeValue iconValue = new AttributeValue(EFieldType.Sprite);

        /// <summary>Locked → Available 的门；空 = 开局即可接。只管状态机，不管任务界面显不显示（那是 <see cref="hiddenInUiList"/>）。</summary>
        public ConditionExpression visibleCondition = new ConditionExpression();

        /// <summary>true = 任何状态都不进任务界面列表（引导任务用）；状态机照常运转。</summary>
        public bool hiddenInUiList;

        /// <summary>能否接取；空 = 可接。</summary>
        public ConditionExpression acceptCondition = new ConditionExpression();

        /// <summary>满足接取条件即自动接取。</summary>
        public bool autoAccept;

        /// <summary>目标全达成即自动交付。</summary>
        public bool autoTurnIn;

        /// <summary>
        /// 达成后是否持久。true：布尔型目标一旦达成不再回退，任务完成后不会退回进行中。
        /// false（默认）：交付前每次重算都重新判布尔型目标，条件不再满足就算未达成，已完成的任务退回进行中。
        /// 计数型目标的计数只增不减，已交付的任务不再回退，都与本开关无关。
        /// </summary>
        public bool persistent;

        /// <summary>任务目标。</summary>
        public List<QuestObjective> objectives = new List<QuestObjective>();

        /// <summary>效果：各组的 phase 取 <see cref="QuestPhases"/>，进入对应状态时执行。</summary>
        public EffectExpression effects = new EffectExpression();

        /// <summary>来自模板 schema 的自定义属性值。</summary>
        public List<AttributeEntry> values = new List<AttributeEntry>();

        protected override List<AttributeEntry> AttributeEntries => values;

        public QuestDefinition() { }

        public QuestDefinition(string id, string templateRef = null)
        {
            this.id          = id;
            this.templateRef = templateRef;
        }

        /// <summary>按 id 找目标的下标；没有返回 -1。</summary>
        public int IndexOfObjective(string objectiveId)
        {
            if (string.IsNullOrEmpty(objectiveId) || objectives == null) return -1;
            for (int i = 0; i < objectives.Count; i++)
                if (objectives[i] != null && objectives[i].id == objectiveId) return i;
            return -1;
        }

        /// <summary>显示名（本地化优先 → 纯文本，均空回退 <see cref="id"/>）。</summary>
        public string ResolveDisplayName()
        {
            string s = displayText != null ? displayText.ResolveText() : null;
            return !string.IsNullOrEmpty(s) ? s : id;
        }

        /// <summary>
        /// 归一（幂等）：补 null、剔除 null 目标。效果组的空 phase 改写为 <see cref="QuestPhases.OnComplete"/> ——
        /// <see cref="EffectRunner"/> 把空 phase 当通配，留着会在接取、完成、交付各执行一遍。
        /// </summary>
        public void Normalize()
        {
            displayText      ??= new TextValue();
            descriptionText  ??= new TextValue();
            iconValue        ??= new AttributeValue(EFieldType.Sprite);
            visibleCondition ??= new ConditionExpression();
            acceptCondition  ??= new ConditionExpression();
            objectives       ??= new List<QuestObjective>();
            objectives.RemoveAll(o => o == null);
            foreach (var o in objectives)
            {
                o.displayText       ??= new TextValue();
                o.completeCondition ??= new ConditionExpression();
            }
            effects        ??= new EffectExpression();
            effects.groups ??= new List<EffectGroup>();
            effects.groups.RemoveAll(g => g == null);
            foreach (var g in effects.groups)
                if (string.IsNullOrEmpty(g.phase)) g.phase = QuestPhases.OnComplete;
            values ??= new List<AttributeEntry>();
        }

        /// <summary>按来源模板 schema 对账自定义属性值（模板缺失时清空）。</summary>
        public void RebuildAttributes(QuestDatabase database)
        {
            var template = database ? database.GetTemplate(templateRef) : null;
            AttributeSync.Sync(values, template != null ? template.attributes : null);
            InvalidateEntryCache();
        }

        /// <summary>深拷贝。</summary>
        public QuestDefinition Clone()
        {
            var c = new QuestDefinition(id, templateRef)
            {
                groupTagRef      = groupTagRef,
                displayText      = displayText != null ? displayText.Clone() : new TextValue(),
                descriptionText  = descriptionText != null ? descriptionText.Clone() : new TextValue(),
                iconValue        = iconValue != null ? iconValue.Clone() : new AttributeValue(EFieldType.Sprite),
                visibleCondition = visibleCondition != null ? visibleCondition.Clone() : new ConditionExpression(),
                hiddenInUiList   = hiddenInUiList,
                acceptCondition  = acceptCondition != null ? acceptCondition.Clone() : new ConditionExpression(),
                autoAccept       = autoAccept,
                autoTurnIn       = autoTurnIn,
                persistent       = persistent,
                effects          = effects != null ? effects.Clone() : new EffectExpression(),
            };
            if (objectives != null) foreach (var o in objectives) if (o != null) c.objectives.Add(o.Clone());
            if (values != null) foreach (var e in values) if (e != null) c.values.Add(e.Clone());
            return c;
        }
    }

    /// <summary>任务模板：名称 / 色点 / 自定义字段 schema（来自 <see cref="ConfigTemplateBase"/>）。</summary>
    [Serializable]
    public class QuestTemplate : ConfigTemplateBase
    {
        public QuestTemplate() { }
        public QuestTemplate(string name) : base(name) { }

        public QuestTemplate Clone()
        {
            var c = new QuestTemplate();
            CopyTo(c);
            return c;
        }
    }

    /// <summary>任务分组标签（主线 / 支线 / 日常 / 引导……）。基础信息由 <see cref="GroupTag"/> 承载。</summary>
    [Serializable]
    public class QuestGroupTag : GroupTag
    {
        public QuestGroupTag() { }
        public QuestGroupTag(string newId, string newDisplayName = null) : base(newId, newDisplayName) { }

        public QuestGroupTag Clone()
        {
            var c = new QuestGroupTag();
            CopyTo(c);
            return c;
        }
    }
}
