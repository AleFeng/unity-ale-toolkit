using System;
using System.Collections.Generic;
using Ale.Condition;
using Ale.Effect;

namespace Ale.Quest
{
    internal static class QuestStateParam
    {
        /// <summary>状态参数的下拉选项（存下标 = <see cref="EQuestState"/> 的值）。</summary>
        public static readonly string[] Choices = Enum.GetNames(typeof(EQuestState));
    }

    /// <summary>判定器：任务处于某状态。键 <c>Quest.IsState</c>，读上下文的 <see cref="IQuestStateSource"/>。</summary>
    [ConditionEvaluator("Quest.IsState")]
    public sealed class QuestIsStateEvaluator : IConditionEvaluator
    {
        private static readonly ConditionParamDef[] Schema =
        {
            new ConditionParamDef("questId", ConditionParamType.String, false, "任务"),
            new ConditionParamDef("state",   ConditionParamType.Enum,   false, "状态", choices: QuestStateParam.Choices),
        };

        public string Key => "Quest.IsState";
        public string DisplayName => "任务状态";
        public string Category => "Quest";
        public IReadOnlyList<ConditionParamDef> ParamSchema => Schema;

        public bool Evaluate(IReadOnlyList<ConditionParam> parameters, IConditionContext ctx)
        {
            var src = ctx?.GetService<IQuestStateSource>();
            string questId = parameters.Find("questId")?.GetString();
            if (src == null || string.IsNullOrEmpty(questId)) return false;
            return src.GetState(questId) == (EQuestState)(parameters.Find("state")?.GetEnum() ?? 0);
        }
    }

    /// <summary>判定器：任务的某个目标已达成。键 <c>Quest.ObjectiveDone</c>，读上下文的 <see cref="IQuestStateSource"/>。</summary>
    [ConditionEvaluator("Quest.ObjectiveDone")]
    public sealed class QuestObjectiveDoneEvaluator : IConditionEvaluator
    {
        private static readonly ConditionParamDef[] Schema =
        {
            new ConditionParamDef("questId",     ConditionParamType.String, false, "任务"),
            new ConditionParamDef("objectiveId", ConditionParamType.String, false, "目标"),
        };

        public string Key => "Quest.ObjectiveDone";
        public string DisplayName => "任务目标已达成";
        public string Category => "Quest";
        public IReadOnlyList<ConditionParamDef> ParamSchema => Schema;

        public bool Evaluate(IReadOnlyList<ConditionParam> parameters, IConditionContext ctx)
        {
            var src = ctx?.GetService<IQuestStateSource>();
            string questId = parameters.Find("questId")?.GetString();
            string objectiveId = parameters.Find("objectiveId")?.GetString();
            return src != null && !string.IsNullOrEmpty(questId) && src.IsObjectiveDone(questId, objectiveId);
        }
    }

    /// <summary>效果：强制设置任务状态（不检查条件、不执行阶段效果）。键 <c>Quest.SetState</c>，经上下文的 <see cref="IQuestStateSink"/>。</summary>
    [EffectExecutor("Quest.SetState")]
    public sealed class QuestSetStateEffect : IEffectExecutor
    {
        private static readonly EffectParamDef[] Schema =
        {
            new EffectParamDef("questId", EffectParamType.String, false, "任务"),
            new EffectParamDef("state",   EffectParamType.Enum,   false, "状态", choices: QuestStateParam.Choices),
        };

        public string Key => "Quest.SetState";
        public string DisplayName => "设置任务状态";
        public string Category => "Quest";
        public IReadOnlyList<EffectParamDef> ParamSchema => Schema;

        public EffectResult Execute(IReadOnlyList<EffectParam> parameters, IEffectContext ctx)
        {
            var sink = ctx?.GetService<IQuestStateSink>();
            if (sink == null) return EffectResult.Failed("缺少 IQuestStateSink 服务");
            string questId = parameters.Find("questId")?.GetString();
            if (string.IsNullOrEmpty(questId)) return EffectResult.Failed("questId 为空");
            var state = (EQuestState)(parameters.Find("state")?.GetEnum() ?? 0);
            return sink.SetState(questId, state) ? EffectResult.Applied : EffectResult.Failed($"任务 {questId} 不存在");
        }
    }
}
