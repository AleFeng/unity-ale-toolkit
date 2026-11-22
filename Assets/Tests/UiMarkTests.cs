using System.Collections.Generic;
using Ale.UiMark;
using NUnit.Framework;
using UnityEngine;

namespace Ale.Toolkit.Tests
{
    /// <summary>
    /// UI 打点：「激活状态」触发源只认基线之后的变化（预制体加载、对象池复用重新记基线，不误报），
    /// 「只在游戏进行中」过滤，代码上报，以及 key 的两种写法。
    /// </summary>
    public class UiMarkTests
    {
        private readonly List<string> _reported = new List<string>();
        private readonly List<Object> _created = new List<Object>();

        private void OnReported(string key) => _reported.Add(key);

        [SetUp]
        public void SetUp()
        {
            _reported.Clear();
            UiMarks.Reported += OnReported;
        }

        [TearDown]
        public void TearDown()
        {
            UiMarks.Reported -= OnReported;
            UiMarks.IsGameRunning = null;
            foreach (var o in _created) if (o) Object.DestroyImmediate(o);
            _created.Clear();
        }

        private GameObject Make(string name, Transform parent = null, bool active = true)
        {
            var go = new GameObject(name);
            if (parent) go.transform.SetParent(parent, false);
            else _created.Add(go);
            go.SetActive(active);
            return go;
        }

        [Test]
        public void ActiveTrigger_FiresOnlyOnEdgeAfterBaseline()
        {
            var content = Make("Content", active: false);
            var t = new UiMarkActiveTrigger { target = content };
            t.Begin(null);
            Assert.IsFalse(t.Check());

            content.SetActive(true);
            Assert.IsTrue(t.Check(), "由假变真触发");
            Assert.IsFalse(t.Check(), "保持激活不重复触发");
            content.SetActive(false);
            Assert.IsFalse(t.Check(), "由真变假不触发（whenActivated）");
            content.SetActive(true);
            Assert.IsTrue(t.Check(), "再次打开再触发一次");

            var off = new UiMarkActiveTrigger { target = content, whenActivated = false };
            off.Begin(null);
            content.SetActive(false);
            Assert.IsTrue(off.Check(), "反向：由真变假触发");
        }

        [Test]
        public void ActiveTrigger_BaselineOnBegin_NoFalseReportOnLoadOrPoolReuse()
        {
            // 预制体加载：内容根本来就是激活的
            var root = Make("Window");
            var content = Make("Content", root.transform);
            var t = new UiMarkActiveTrigger { target = content };
            t.Begin(null);
            Assert.IsFalse(t.Check(), "加载时已激活不算打开");

            // 对象池复用：整个窗口停用再启用，组件 OnEnable 重新记基线
            root.SetActive(false);
            root.SetActive(true);
            t.Begin(null);
            Assert.IsFalse(t.Check(), "复用不算打开");

            content.SetActive(false);
            t.Check();
            content.SetActive(true);
            Assert.IsTrue(t.Check(), "之后真打开照常触发");
        }

        [Test]
        public void ActiveTrigger_FollowsActiveInHierarchy_NullTargetNeverFires()
        {
            var parent = Make("Parent", active: false);
            var child = Make("Child", parent.transform);
            var t = new UiMarkActiveTrigger { target = child };
            t.Begin(null);
            parent.SetActive(true);
            Assert.IsTrue(t.Check(), "父级打开让目标变为激活，也算");

            var none = new UiMarkActiveTrigger();
            none.Begin(null);
            Assert.IsFalse(none.Check());
        }

        [Test]
        public void Report_OnlyWhileGameRunningFilter_AndEmptyKey()
        {
            Assert.IsTrue(UiMarks.Report("UI.View.A"), "宿主未接线时视为进行中");
            UiMarks.IsGameRunning = () => false;
            Assert.IsFalse(UiMarks.Report("UI.View.B"), "不在游戏进行中不报");
            Assert.IsTrue(UiMarks.Report("UI.View.C", onlyWhileGameRunning: false), "关掉过滤照报");
            UiMarks.IsGameRunning = () => true;
            Assert.IsFalse(UiMarks.Report(""), "空 key 不报");
            Assert.IsFalse(UiMarks.Report(null));
            CollectionAssert.AreEqual(new[] { "UI.View.A", "UI.View.C" }, _reported);
        }

        [Test]
        public void Marker_KeyFollowsKeyType()
        {
            var go = Make("Marker");
            var m = go.AddComponent<UiMarker>();
            m.key = "UI.View.Str";
            m.tagKey = "UI.View.Tag";
            Assert.AreEqual("UI.View.Str", m.Key);
            m.keyType = UiMarker.KeyType.GameplayTag;
            Assert.AreEqual("UI.View.Tag", m.Key);
            Assert.AreEqual(1, m.triggers.Count, "默认带一个激活状态触发源");
            Assert.IsInstanceOf<UiMarkActiveTrigger>(m.triggers[0]);
            Assert.IsTrue(m.onlyWhileGameRunning, "默认只在游戏进行中上报");
        }
    }
}
