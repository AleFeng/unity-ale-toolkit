using System;
using System.Collections.Generic;

namespace Ale.Quest
{
    /// <summary>单个任务的进度（运行时 + 存档）。<see cref="objectiveCounts"/> 与定义的目标按下标对应。</summary>
    [Serializable]
    public class QuestProgress
    {
        public string questId;
        public EQuestState state;
        public List<int> objectiveCounts = new List<int>();

        public QuestProgress() { }

        public QuestProgress(string questId) { this.questId = questId; }

        public QuestProgress Clone() => new QuestProgress
        {
            questId         = questId,
            state           = state,
            objectiveCounts = objectiveCounts != null ? new List<int>(objectiveCounts) : new List<int>(),
        };
    }

    /// <summary>任务系统的存档：<see cref="QuestRuntimeManager"/> 的 TState，装全部任务的进度。</summary>
    [Serializable]
    public class QuestSaveData
    {
        public List<QuestProgress> quests = new List<QuestProgress>();
    }

    /// <summary>判定器读任务状态用的服务（宿主把 <see cref="QuestRuntimeManager"/> 按此接口登记进条件上下文）。</summary>
    public interface IQuestStateSource
    {
        EQuestState GetState(string questId);
        bool IsObjectiveDone(string questId, string objectiveId);
    }

    /// <summary>效果 <c>Quest.SetState</c> 用的服务（宿主把 <see cref="QuestRuntimeManager"/> 按此接口登记进效果上下文）。</summary>
    public interface IQuestStateSink
    {
        /// <summary>强制设置任务状态；任务不存在返回 false。</summary>
        bool SetState(string questId, EQuestState state);
    }
}
