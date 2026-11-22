using System;
using System.Collections.Generic;
using Ale.Condition;
using Ale.Effect;
using Ale.Toolkit.Runtime;

namespace Ale.Quest
{
    /// <summary>
    /// 任务运行时：按 <see cref="QuestDataManager"/> 里的定义推进状态机 Locked → Available → Active → Completed → TurnedIn。
    /// <list type="bullet">
    ///   <item>不轮询：宿主在相关事件（时段、剧情、仓库变化……）时 <see cref="MarkDirty"/>，本组件在 LateUpdate 统一重算一次。
    ///         一次重算里状态变化会再置脏（任务链），连续推进到稳定为止，每帧最多 <see cref="MaxPassesPerFrame"/> 轮，剩下的留到下一帧。</item>
    ///   <item>条件用 <see cref="ConditionContext"/> 求值，效果用 <see cref="EffectContext"/> 执行，两者都由宿主接线。
    ///         进入 Active / Completed / TurnedIn 时分别执行 <see cref="QuestPhases"/> 对应阶段的效果组。</item>
    ///   <item>目标：布尔型在任务进行中条件通过即达成，交付前是否会回退看 <see cref="QuestDefinition.persistent"/>；
    ///         计数型经 <see cref="ReportCounter"/> 累加，计满即达成，计数只增不减。</item>
    ///   <item>存档实现 <see cref="ISaveableRuntime{TState}"/>；读档与重置后置脏，下一帧按当前条件追上。</item>
    /// </list>
    /// </summary>
    public class QuestRuntimeManager : ToolkitMonoSingleton<QuestRuntimeManager>,
        ISaveableRuntime<QuestSaveData>, IQuestStateSource, IQuestStateSink
    {
        /// <summary>一帧里重算的最多轮数（防止效果互相改状态时死循环）。</summary>
        public const int MaxPassesPerFrame = 32;

        /// <summary>求值任务条件用的上下文（宿主接线；为 null 时只有空条件能通过）。</summary>
        public IConditionContext ConditionContext { get; set; }

        /// <summary>执行任务效果用的上下文（宿主接线）。</summary>
        public IEffectContext EffectContext { get; set; }

        /// <summary>判定器注册表；null = <see cref="Ale.Condition.ConditionRegistry.Default"/>。</summary>
        public ConditionRegistry ConditionRegistry { get; set; }

        /// <summary>效果执行器注册表；null = <see cref="Ale.Effect.EffectRegistry.Default"/>。</summary>
        public EffectRegistry EffectRegistry { get; set; }

        /// <summary>任务状态变化（任务 id、旧状态、新状态）。强制设置也会发；读档、重置不发。</summary>
        public event Action<string, EQuestState, EQuestState> OnQuestStateChanged;

        private readonly Dictionary<string, QuestProgress> _progress = new Dictionary<string, QuestProgress>();
        private bool _dirty;
        private bool _processing;

        /// <summary>是否等待重算。</summary>
        public bool IsDirty => _dirty;

        private static IReadOnlyList<QuestDefinition> Quests => QuestDataManager.Instance.Quests;

        #region 查询

        public EQuestState GetState(string questId)
            => questId != null && _progress.TryGetValue(questId, out var p) ? p.state : EQuestState.Locked;

        public bool IsObjectiveDone(string questId, string objectiveId)
        {
            var def = QuestDataManager.Instance.GetQuest(questId);
            int i = def != null ? def.IndexOfObjective(objectiveId) : -1;
            return i >= 0 && questId != null && _progress.TryGetValue(questId, out var p)
                && Count(p, i) >= def.objectives[i].Required;
        }

        /// <summary>任务进度的副本（没有记录的任务返回 Locked、计数全 0）。</summary>
        public QuestProgress GetProgress(string questId)
        {
            var def = QuestDataManager.Instance.GetQuest(questId);
            var copy = questId != null && _progress.TryGetValue(questId, out var p) ? p.Clone() : new QuestProgress(questId);
            if (def != null) EnsureCounts(def, copy);
            return copy;
        }

        #endregion

        #region 操作

        /// <summary>置脏：下一次 LateUpdate 统一重算。</summary>
        public void MarkDirty() => _dirty = true;

        /// <summary>接取：任务须为 Available 且接取条件通过。</summary>
        public bool TryAccept(string questId)
        {
            var def = QuestDataManager.Instance.GetQuest(questId);
            if (def == null) return false;
            var p = GetOrCreate(def);
            if (p.state != EQuestState.Available || !Passes(def.acceptCondition)) return false;
            Transition(def, p, EQuestState.Active, runEffects: true);
            return true;
        }

        /// <summary>交付：任务须为 Completed。</summary>
        public bool TryTurnIn(string questId)
        {
            var def = QuestDataManager.Instance.GetQuest(questId);
            if (def == null) return false;
            var p = GetOrCreate(def);
            if (p.state != EQuestState.Completed) return false;
            Transition(def, p, EQuestState.TurnedIn, runEffects: true);
            return true;
        }

        /// <summary>
        /// 强制设置状态（效果 <c>Quest.SetState</c> 用）：不检查条件、不执行阶段效果，照常发 <see cref="OnQuestStateChanged"/>。
        /// 设回 Locked / Available 时目标计数清零。任务不存在返回 false。
        /// </summary>
        public bool SetState(string questId, EQuestState state)
        {
            var def = QuestDataManager.Instance.GetQuest(questId);
            if (def == null) return false;
            Transition(def, GetOrCreate(def), state, runEffects: false);
            return true;
        }

        /// <summary>
        /// 计数上报：进行中任务里 <see cref="QuestObjective.counterKey"/> 等于 <paramref name="counterKey"/> 的计数型目标，
        /// 达成判定通过的各加 <paramref name="amount"/>（加到所需数为止）。
        /// </summary>
        public void ReportCounter(string counterKey, int amount = 1)
        {
            if (string.IsNullOrEmpty(counterKey) || amount <= 0) return;
            foreach (var def in Quests)
            {
                if (GetState(def.id) != EQuestState.Active) continue;
                var p = GetOrCreate(def);
                for (int i = 0; i < def.objectives.Count; i++)
                {
                    var o = def.objectives[i];
                    if (!o.IsCounter || o.counterKey != counterKey || p.objectiveCounts[i] >= o.Required) continue;
                    if (!Passes(o.completeCondition)) continue;
                    p.objectiveCounts[i] = Math.Min(o.Required, p.objectiveCounts[i] + amount);
                    _dirty = true;
                }
            }
        }

        #endregion

        #region 重算

        private void LateUpdate()
        {
            if (_dirty) ProcessDirty();
        }

        /// <summary>
        /// 立即重算到稳定（平时由 LateUpdate 在置脏后调用；需要同步结果时可直接调）。
        /// 重算期间再被调用（如状态变化事件的回调里）只置脏，由外层这次接着算。
        /// </summary>
        public void ProcessDirty()
        {
            if (_processing) { _dirty = true; return; }
            _processing = true;
            try
            {
                for (int pass = 0; _dirty && pass < MaxPassesPerFrame; pass++)
                {
                    _dirty = false;
                    foreach (var def in Quests) Advance(def);
                }
            }
            finally { _processing = false; }
        }

        private void Advance(QuestDefinition def)
        {
            var p = GetOrCreate(def);
            if (p.state == EQuestState.Locked && Passes(def.visibleCondition))
                Transition(def, p, EQuestState.Available, runEffects: true);
            if (p.state == EQuestState.Available && def.autoAccept && Passes(def.acceptCondition))
                Transition(def, p, EQuestState.Active, runEffects: true);
            if (p.state == EQuestState.Active || (p.state == EQuestState.Completed && !def.persistent))
            {
                for (int i = 0; i < def.objectives.Count; i++)
                {
                    var o = def.objectives[i];
                    if (o.IsCounter || (def.persistent && p.objectiveCounts[i] >= 1)) continue;   // 持久：达成后不再判
                    p.objectiveCounts[i] = Passes(o.completeCondition) ? 1 : 0;
                }
                bool done = AllRequiredDone(def, p);
                if (p.state == EQuestState.Active && done)
                    Transition(def, p, EQuestState.Completed, runEffects: true);
                else if (p.state == EQuestState.Completed && !done)
                    Transition(def, p, EQuestState.Active, runEffects: false);   // 未持久：交付前条件不再满足，退回进行中（不重跑 onAccept）
            }
            if (p.state == EQuestState.Completed && def.autoTurnIn)
                Transition(def, p, EQuestState.TurnedIn, runEffects: true);
        }

        private static bool AllRequiredDone(QuestDefinition def, QuestProgress p)
        {
            for (int i = 0; i < def.objectives.Count; i++)
                if (!def.objectives[i].optional && p.objectiveCounts[i] < def.objectives[i].Required) return false;
            return true;
        }

        private void Transition(QuestDefinition def, QuestProgress p, EQuestState to, bool runEffects)
        {
            var from = p.state;
            if (from == to) return;
            p.state = to;
            if (to <= EQuestState.Available)
                for (int i = 0; i < p.objectiveCounts.Count; i++) p.objectiveCounts[i] = 0;
            _dirty = true;   // 任务状态变化本身也是重算来源（任务链）

            // 先发事件再执行效果：效果里若再改状态（Quest.SetState），事件顺序仍是一条连贯的状态链
            OnQuestStateChanged?.Invoke(def.id, from, to);

            string phase = to == EQuestState.Active ? QuestPhases.OnAccept
                         : to == EQuestState.Completed ? QuestPhases.OnComplete
                         : to == EQuestState.TurnedIn ? QuestPhases.OnTurnIn : null;
            if (runEffects && phase != null && def.effects != null && !def.effects.IsEmpty)
                EffectRunner.Run(def.effects, EffectContext, phase, EffectRegistry, ConditionRegistry);
        }

        private bool Passes(ConditionExpression expr)
            => expr == null || expr.IsEmpty || ConditionEngine.Evaluate(expr, ConditionContext, ConditionRegistry).Passed;

        private QuestProgress GetOrCreate(QuestDefinition def)
        {
            if (!_progress.TryGetValue(def.id, out var p))
                _progress[def.id] = p = new QuestProgress(def.id);
            EnsureCounts(def, p);
            return p;
        }

        private static void EnsureCounts(QuestDefinition def, QuestProgress p)
        {
            p.objectiveCounts ??= new List<int>();
            while (p.objectiveCounts.Count < def.objectives.Count) p.objectiveCounts.Add(0);
        }

        private static int Count(QuestProgress p, int i)
            => p.objectiveCounts != null && i < p.objectiveCounts.Count ? p.objectiveCounts[i] : 0;

        #endregion

        #region 存档（ISaveableRuntime）

        /// <summary>全部任务进度的深拷贝（只存离开初始态的任务），装在一条 <see cref="QuestSaveData"/> 里。</summary>
        public List<QuestSaveData> GetSaveData()
        {
            var data = new QuestSaveData();
            foreach (var p in _progress.Values)
                if (p.state != EQuestState.Locked || p.objectiveCounts.Exists(c => c != 0))
                    data.quests.Add(p.Clone());
            return new List<QuestSaveData> { data };
        }

        /// <summary>覆盖式读档：先清空再按存档重建；null 与空 id 的条目跳过。读完置脏。</summary>
        public void LoadSaveData(List<QuestSaveData> data)
        {
            _progress.Clear();
            if (data != null)
                foreach (var d in data)
                {
                    if (d?.quests == null) continue;
                    foreach (var p in d.quests)
                        if (p != null && !string.IsNullOrEmpty(p.questId))
                            _progress[p.questId] = p.Clone();
                }
            _dirty = true;
        }

        /// <summary>清空全部进度（新游戏）。清完置脏，下一帧按条件解锁开局任务。</summary>
        public void ResetAll()
        {
            _progress.Clear();
            _dirty = true;
        }

        #endregion
    }
}
