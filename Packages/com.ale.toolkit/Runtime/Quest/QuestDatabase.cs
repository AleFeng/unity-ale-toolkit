using System;
using System.Collections.Generic;
using Ale.Toolkit.Runtime;
using UnityEngine;

namespace Ale.Quest
{
    /// <summary>
    /// 任务库（ScriptableObject，项目级可多份）：枚举类型（自定义属性用）、任务模板、任务分组标签、任务定义。
    /// 运行时经 <see cref="QuestDataManager.Register"/> 登记后，<see cref="QuestRuntimeManager"/> 按定义推进状态机。
    /// </summary>
    [CreateAssetMenu(menuName = "Ale/Quest/Quest Database", fileName = "QuestDatabase")]
    public class QuestDatabase : ScriptableObject, IEnumTypeSource
    {
        [SerializeField] private List<EnumType>        enumTypes = new List<EnumType>();
        [SerializeField] private List<QuestTemplate>   templates = new List<QuestTemplate>();
        [SerializeField] private List<QuestGroupTag>   groupTags = new List<QuestGroupTag>();
        [SerializeField] private List<QuestDefinition> quests    = new List<QuestDefinition>();

        public List<EnumType>        EnumTypesList => enumTypes;
        public List<QuestTemplate>   Templates     => templates;
        public List<QuestGroupTag>   GroupTags     => groupTags;
        public List<QuestDefinition> Quests        => quests;

        IReadOnlyList<EnumType> IEnumTypeSource.EnumTypes => enumTypes;

        public EnumType        GetEnumType(string enumName) => Find(enumTypes, enumName, e => e.name);
        public QuestTemplate   GetTemplate(string name)     => Find(templates, name, t => t.name);
        public QuestGroupTag   GetGroupTag(string tagId)    => Find(groupTags, tagId, t => t.id);
        public QuestDefinition GetQuest(string questId)     => Find(quests, questId, q => q.id);

        private static T Find<T>(List<T> list, string key, Func<T, string> keyOf) where T : class
        {
            if (string.IsNullOrEmpty(key) || list == null) return null;
            foreach (var item in list)
                if (item != null && keyOf(item) == key) return item;
            return null;
        }

        /// <summary>归一全部任务定义（幂等）。</summary>
        public void NormalizeAll()
        {
            quests.RemoveAll(q => q == null);
            foreach (var q in quests) q.Normalize();
        }

        /// <summary>按模板 schema 对账全部任务的自定义属性值（幂等）。</summary>
        public void RebuildAllAttributes()
        {
            foreach (var q in quests) q?.RebuildAttributes(this);
        }

        /// <summary>
        /// 校验：重复键、模板 / 分组标签引用悬空、任务内目标 id 重复、计数型目标没有计数来源键。返回是否无错误。
        /// </summary>
        public bool Validate(out List<string> errors)
        {
            errors = new List<string>();
            CheckDuplicates(templates, t => t.name, "任务模板 name", errors);
            CheckDuplicates(groupTags, t => t.id,   "任务分组标签 id", errors);
            CheckDuplicates(quests,    q => q.id,   "任务 id", errors);
            foreach (var q in quests)
            {
                if (q == null) continue;
                if (!string.IsNullOrEmpty(q.templateRef) && GetTemplate(q.templateRef) == null)
                    errors.Add($"任务[{q.id}].templateRef → 任务模板 '{q.templateRef}' 不存在");
                if (!string.IsNullOrEmpty(q.groupTagRef) && GetGroupTag(q.groupTagRef) == null)
                    errors.Add($"任务[{q.id}].groupTagRef → 分组标签 '{q.groupTagRef}' 不存在");
                if (q.objectives == null) continue;
                CheckDuplicates(q.objectives, o => o.id, $"任务[{q.id}] 的目标 id", errors);
                foreach (var o in q.objectives)
                    if (o != null && o.IsCounter && string.IsNullOrEmpty(o.counterKey))
                        errors.Add($"任务[{q.id}] 目标[{o.id}]：计数型（requiredCount={o.requiredCount}）没有 counterKey，永远计不满");
            }
            return errors.Count == 0;
        }

        private static void CheckDuplicates<T>(List<T> list, Func<T, string> keyOf, string noun, List<string> errors) where T : class
        {
            var seen = new HashSet<string>();
            var dup  = new HashSet<string>();
            foreach (var item in list)
            {
                if (item == null) continue;
                string key = keyOf(item);
                if (string.IsNullOrWhiteSpace(key)) continue;
                if (!seen.Add(key)) dup.Add(key);
            }
            if (dup.Count > 0) errors.Add($"存在重复的{noun}：{string.Join(", ", dup)}");
        }
    }
}
