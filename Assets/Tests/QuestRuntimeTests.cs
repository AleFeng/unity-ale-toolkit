using System.Collections.Generic;
using Ale.Condition;
using Ale.Effect;
using Ale.Quest;
using NUnit.Framework;
using UnityEngine;

namespace Ale.Toolkit.Tests
{
    /// <summary>
    /// Quest 模块：状态机的全部转移（解锁 / 接取 / 完成 / 交付、自动接取与自动交付、任务链、强制设置）、
    /// 布尔型与计数型目标、阶段效果、存档往返，以及效果互相改状态时的每帧轮数上限。
    /// </summary>
    public class QuestRuntimeTests
    {
        private sealed class Flags : IConditionFlagSource, IEffectFlagSink
        {
            public readonly HashSet<string> Set = new HashSet<string>();
            public bool HasFlag(string flag) => Set.Contains(flag);
            public void SetFlag(string flag, bool value) { if (value) Set.Add(flag); else Set.Remove(flag); }
        }

        private QuestDatabase _db;
        private GameObject _go;
        private QuestRuntimeManager _qm;
        private Flags _flags;
        private EffectContext _ctx;
        private ConditionRegistry _conditions;
        private EffectRegistry _effects;
        private readonly List<string> _log = new List<string>();

        [SetUp]
        public void SetUp()
        {
            _db = ScriptableObject.CreateInstance<QuestDatabase>();
            QuestDataManager.Instance.ClearDatabases();
            QuestDataManager.Instance.Register(_db);

            _go = new GameObject("QuestRuntimeTests");
            _qm = _go.AddComponent<QuestRuntimeManager>();   // 编辑模式不跑 Awake，单例不登记，测试直接用组件

            _flags = new Flags();
            _ctx = new EffectContext();
            _ctx.RegisterService<IConditionFlagSource>(_flags);
            _ctx.RegisterService<IEffectFlagSink>(_flags);
            _ctx.RegisterService<IQuestStateSource>(_qm);
            _ctx.RegisterService<IQuestStateSink>(_qm);

            _conditions = new ConditionRegistry();
            _conditions.AutoRegisterFromAssemblies();
            _effects = new EffectRegistry();
            _effects.AutoRegisterFromAssemblies();

            _qm.ConditionContext = _ctx;
            _qm.EffectContext = _ctx;
            _qm.ConditionRegistry = _conditions;
            _qm.EffectRegistry = _effects;
            _log.Clear();
            _qm.OnQuestStateChanged += (id, from, to) => _log.Add($"{id}:{from}>{to}");
        }

        [TearDown]
        public void TearDown()
        {
            QuestDataManager.Instance.ClearDatabases();
            Object.DestroyImmediate(_go);
            Object.DestroyImmediate(_db);
        }

        #region 构造

        private QuestDefinition Add(string id)
        {
            var q = new QuestDefinition(id);
            _db.Quests.Add(q);
            QuestDataManager.Instance.InvalidateIndex();
            return q;
        }

        private static ConditionExpression Expr(ConditionItem item)
        {
            var group = new ConditionGroup();
            group.items.Add(item);
            var e = new ConditionExpression();
            e.groups.Add(group);
            return e;
        }

        private static ConditionExpression Flag(string flag)
        {
            var item = new ConditionItem("Condition.HasFlag");
            var p = new ConditionParam("flag", ConditionParamType.String);
            p.SetString(flag);
            item.parameters.Add(p);
            return Expr(item);
        }

        private static ConditionExpression IsState(string questId, EQuestState state)
        {
            var item = new ConditionItem("Quest.IsState");
            var q = new ConditionParam("questId", ConditionParamType.String); q.SetString(questId);
            var s = new ConditionParam("state", ConditionParamType.Enum);     s.SetEnum((long)state);
            item.parameters.Add(q);
            item.parameters.Add(s);
            return Expr(item);
        }

        private static EffectGroup SetFlagOn(string phase, string flag)
        {
            var item = new EffectItem("Effect.SetFlag");
            var f = new EffectParam("flag", EffectParamType.String); f.SetString(flag);
            var v = new EffectParam("value", EffectParamType.Bool);  v.SetBool(true);
            item.parameters.Add(f);
            item.parameters.Add(v);
            var g = new EffectGroup(phase);
            g.items.Add(item);
            return g;
        }

        private static EffectItem SetStateItem(string questId, EQuestState state)
        {
            var item = new EffectItem("Quest.SetState");
            var q = new EffectParam("questId", EffectParamType.String); q.SetString(questId);
            var s = new EffectParam("state", EffectParamType.Enum);     s.SetEnum((long)state);
            item.parameters.Add(q);
            item.parameters.Add(s);
            return item;
        }

        private static QuestObjective Objective(string id, ConditionExpression condition, bool optional = false)
            => new QuestObjective { id = id, completeCondition = condition, optional = optional };

        #endregion

        [Test]
        public void Locked_BecomesAvailable_OnlyWhenVisibleConditionPasses()
        {
            Add("q").visibleCondition = Flag("open");

            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Locked, _qm.GetState("q"));

            _flags.SetFlag("open", true);
            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Available, _qm.GetState("q"));
            CollectionAssert.AreEqual(new[] { "q:Locked>Available" }, _log);
            Assert.IsFalse(_qm.IsDirty);
        }

        [Test]
        public void TryAccept_NeedsAvailableAndAcceptCondition_RunsOnAcceptEffects()
        {
            var q = Add("q");
            q.acceptCondition = Flag("ok");
            q.effects.groups.Add(SetFlagOn(QuestPhases.OnAccept, "accepted"));

            Assert.IsFalse(_qm.TryAccept("q"), "Locked 不能接");
            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Available, _qm.GetState("q"), "没有自动接取，停在 Available");
            Assert.IsFalse(_qm.TryAccept("q"), "接取条件不通过");

            _flags.SetFlag("ok", true);
            Assert.IsTrue(_qm.TryAccept("q"));
            Assert.AreEqual(EQuestState.Active, _qm.GetState("q"));
            Assert.IsTrue(_flags.HasFlag("accepted"), "接取时执行 onAccept");
            Assert.IsFalse(_qm.TryAccept("q"), "已接取不能再接");
        }

        [Test]
        public void Persistent_BooleanObjectiveLatches_OptionalIgnored_CompleteThenManualTurnIn()
        {
            var q = Add("q");
            q.autoAccept = true;
            q.persistent = true;
            q.objectives.Add(Objective("o1", Flag("a")));
            q.objectives.Add(Objective("o2", Flag("never"), optional: true));
            q.effects.groups.Add(SetFlagOn(QuestPhases.OnComplete, "completed"));
            q.effects.groups.Add(SetFlagOn(QuestPhases.OnTurnIn, "turnedIn"));

            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Active, _qm.GetState("q"));
            Assert.IsFalse(_qm.TryTurnIn("q"), "未完成不能交付");

            _flags.SetFlag("a", true);
            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Completed, _qm.GetState("q"), "可选目标不参与完成判定；没有自动交付，停在 Completed");
            Assert.IsTrue(_qm.IsObjectiveDone("q", "o1"));
            Assert.IsFalse(_qm.IsObjectiveDone("q", "o2"));
            Assert.IsTrue(_flags.HasFlag("completed"));
            Assert.IsFalse(_flags.HasFlag("turnedIn"));

            _flags.SetFlag("a", false);
            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.IsTrue(_qm.IsObjectiveDone("q", "o1"), "持久：布尔型达成后不回退");
            Assert.AreEqual(EQuestState.Completed, _qm.GetState("q"), "持久：完成后不退回进行中");

            Assert.IsTrue(_qm.TryTurnIn("q"));
            Assert.AreEqual(EQuestState.TurnedIn, _qm.GetState("q"));
            Assert.IsTrue(_flags.HasFlag("turnedIn"));
        }

        [Test]
        public void NotPersistent_RegressesBeforeTurnIn_RecompletesAndTurnedInStays()
        {
            var q = Add("q");
            q.autoAccept = true;   // persistent 默认关
            q.objectives.Add(Objective("o", Flag("a")));
            q.effects.groups.Add(SetFlagOn(QuestPhases.OnAccept, "accepted"));
            int completes = 0;
            _qm.OnQuestStateChanged += (id, from, to) => { if (to == EQuestState.Completed) completes++; };

            _flags.SetFlag("a", true);
            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Completed, _qm.GetState("q"));
            _flags.SetFlag("accepted", false);

            _flags.SetFlag("a", false);
            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Active, _qm.GetState("q"), "交付前条件不再满足，退回进行中");
            Assert.IsFalse(_qm.IsObjectiveDone("q", "o"), "目标重新判为未达成");
            Assert.IsFalse(_flags.HasFlag("accepted"), "退回进行中不重跑 onAccept");

            _flags.SetFlag("a", true);
            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Completed, _qm.GetState("q"));
            Assert.AreEqual(2, completes, "再次达成重新走一遍完成");

            Assert.IsTrue(_qm.TryTurnIn("q"));
            _flags.SetFlag("a", false);
            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.TurnedIn, _qm.GetState("q"), "已交付不回退");
        }

        [Test]
        public void AutoAcceptAutoTurnIn_ChainThroughQuestIsState_InOneProcess()
        {
            var a = Add("A");
            a.autoAccept = a.autoTurnIn = true;   // 没有目标：接取即完成
            var b = Add("B");
            b.visibleCondition = IsState("A", EQuestState.TurnedIn);
            b.autoAccept = true;
            b.objectives.Add(Objective("o", Flag("x")));

            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.TurnedIn, _qm.GetState("A"));
            Assert.AreEqual(EQuestState.Active, _qm.GetState("B"));
            CollectionAssert.AreEqual(new[]
            {
                "A:Locked>Available", "A:Available>Active", "A:Active>Completed", "A:Completed>TurnedIn",
                "B:Locked>Available", "B:Available>Active",
            }, _log);
        }

        [Test]
        public void CounterObjective_CountsWhileActiveAndConditionPasses_CapsAtRequired()
        {
            var q = Add("q");
            q.visibleCondition = Flag("open");
            q.autoAccept = true;
            q.objectives.Add(new QuestObjective { id = "kill", requiredCount = 3, counterKey = "Kill", completeCondition = Flag("night") });

            _qm.ReportCounter("Kill", 2);
            _flags.SetFlag("open", true);
            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Active, _qm.GetState("q"));
            Assert.AreEqual(0, _qm.GetProgress("q").objectiveCounts[0], "未接取时的上报不算");

            _qm.ReportCounter("Kill");
            Assert.AreEqual(0, _qm.GetProgress("q").objectiveCounts[0], "达成判定不通过时不计");

            _flags.SetFlag("night", true);
            _qm.ReportCounter("Other", 5);
            _qm.ReportCounter("Kill", 2);
            Assert.AreEqual(2, _qm.GetProgress("q").objectiveCounts[0]);
            _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Active, _qm.GetState("q"));

            _qm.ReportCounter("Kill", 5);
            Assert.AreEqual(3, _qm.GetProgress("q").objectiveCounts[0], "计到所需数为止");
            Assert.IsTrue(_qm.IsDirty, "上报计数置脏");
            _qm.ProcessDirty();
            Assert.AreEqual(EQuestState.Completed, _qm.GetState("q"));
        }

        [Test]
        public void SetStateEffect_Forces_WithoutPhaseEffects_ResetsCountsWhenGoingBack()
        {
            var q = Add("q");
            q.effects.groups.Add(SetFlagOn(QuestPhases.OnAccept, "accepted"));
            q.objectives.Add(new QuestObjective { id = "c", requiredCount = 2, counterKey = "C" });

            var expr = new EffectExpression();
            expr.groups.Add(new EffectGroup());
            expr.groups[0].items.Add(SetStateItem("q", EQuestState.Active));
            var report = expr.Run(_ctx, null, _effects, _conditions);
            Assert.AreEqual(1, report.Applied);
            Assert.AreEqual(EQuestState.Active, _qm.GetState("q"));
            Assert.IsFalse(_flags.HasFlag("accepted"), "强制设置不执行阶段效果");
            CollectionAssert.AreEqual(new[] { "q:Locked>Active" }, _log, "强制设置照常发事件");

            _qm.ReportCounter("C");
            Assert.AreEqual(1, _qm.GetProgress("q").objectiveCounts[0]);
            Assert.IsTrue(_qm.SetState("q", EQuestState.Available));
            Assert.AreEqual(0, _qm.GetProgress("q").objectiveCounts[0], "设回 Available 时计数清零");

            var missing = new EffectExpression();
            missing.groups.Add(new EffectGroup());
            missing.groups[0].items.Add(SetStateItem("nope", EQuestState.Active));
            Assert.AreEqual(1, missing.Run(_ctx, null, _effects, _conditions).Failed, "任务不存在时失败");
        }

        [Test]
        public void ObjectiveDoneEvaluator_ReadsQuestStateSource()
        {
            var q = Add("q");
            q.autoAccept = true;
            q.objectives.Add(Objective("o", Flag("a")));
            q.objectives.Add(Objective("p", Flag("b")));

            var item = new ConditionItem("Quest.ObjectiveDone");
            var qp = new ConditionParam("questId", ConditionParamType.String);     qp.SetString("q");
            var op = new ConditionParam("objectiveId", ConditionParamType.String); op.SetString("o");
            item.parameters.Add(qp);
            item.parameters.Add(op);
            var expr = Expr(item);

            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.IsFalse(expr.Evaluate(_ctx, _conditions).Passed);
            _flags.SetFlag("a", true);
            _qm.MarkDirty(); _qm.ProcessDirty();
            Assert.IsTrue(expr.Evaluate(_ctx, _conditions).Passed);
            Assert.AreEqual(EQuestState.Active, _qm.GetState("q"), "目标 p 还没达成");
            Assert.IsTrue(IsState("q", EQuestState.Active).Evaluate(_ctx, _conditions).Passed);
            Assert.IsFalse(IsState("q", EQuestState.Completed).Evaluate(_ctx, _conditions).Passed);
        }

        [Test]
        public void SaveData_RoundTrip_DeepCopy_OverwriteSemantics_NoEvents()
        {
            var a = Add("A");
            a.autoAccept = a.autoTurnIn = true;
            var b = Add("B");
            b.autoAccept = true;
            b.objectives.Add(new QuestObjective { id = "c", requiredCount = 3, counterKey = "C" });
            Add("C").visibleCondition = Flag("never");

            _qm.MarkDirty(); _qm.ProcessDirty();
            _qm.ReportCounter("C", 2);
            var snapshot = _qm.GetSaveData();

            _qm.SetState("B", EQuestState.Locked);
            _qm.SetState("C", EQuestState.Active);
            Assert.AreEqual(1, snapshot.Count);
            var savedB = snapshot[0].quests.Find(p => p.questId == "B");
            Assert.AreEqual(EQuestState.Active, savedB.state, "取出的存档是深拷贝，不随运行时变化");
            Assert.AreEqual(2, savedB.objectiveCounts[0]);
            Assert.IsNull(snapshot[0].quests.Find(p => p.questId == "C"), "还在初始态的任务不进存档");

            int events = _log.Count;
            snapshot[0].quests.Add(null);
            snapshot[0].quests.Add(new QuestProgress(""));
            _qm.LoadSaveData(snapshot);
            Assert.AreEqual(events, _log.Count, "读档不发事件");
            Assert.AreEqual(EQuestState.TurnedIn, _qm.GetState("A"));
            Assert.AreEqual(EQuestState.Active, _qm.GetState("B"));
            Assert.AreEqual(2, _qm.GetProgress("B").objectiveCounts[0]);
            Assert.AreEqual(EQuestState.Locked, _qm.GetState("C"), "覆盖语义：存档里没有的任务回到初始态");
            Assert.IsTrue(_qm.IsDirty, "读档后置脏，下一帧按条件追上");

            Assert.DoesNotThrow(() => _qm.LoadSaveData(null));
            Assert.AreEqual(EQuestState.Locked, _qm.GetState("A"));
            _qm.LoadSaveData(snapshot);
            _qm.ResetAll();
            Assert.AreEqual(EQuestState.Locked, _qm.GetState("B"), "重置清空全部进度");
        }

        [Test]
        public void EffectsThatKeepResettingState_StopAtMaxPassesPerFrame()
        {
            var q = Add("loop");
            q.autoAccept = q.autoTurnIn = true;
            var g = new EffectGroup(QuestPhases.OnTurnIn);
            g.items.Add(SetStateItem("loop", EQuestState.Locked));
            q.effects.groups.Add(g);

            _qm.MarkDirty();
            _qm.ProcessDirty();
            Assert.IsTrue(_qm.IsDirty, "到轮数上限就停，剩下的留到下一帧");
            Assert.AreEqual(QuestRuntimeManager.MaxPassesPerFrame * 5, _log.Count, "每轮走完一圈五次转移");
        }
    }
}
