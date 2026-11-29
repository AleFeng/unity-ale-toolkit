using System.Collections.Generic;
using Ale.Toolkit.Runtime.UI;
using NUnit.Framework;
using UnityEngine;

namespace Ale.Toolkit.Tests
{
    /// <summary>模态弹窗的打开栈：最上层、关最上层、关闭事件（宿主把返回键转交给插件弹窗用，2.8.0）。</summary>
    public class ModalPopupStackTests
    {
        private sealed class TestPopup : UiwModalPopupBase { }

        private readonly List<GameObject> _created = new List<GameObject>();

        private TestPopup NewPopup(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            _created.Add(go);
            return go.AddComponent<TestPopup>();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var go in _created) if (go) Object.DestroyImmediate(go);
            _created.Clear();
        }

        [Test]
        public void CloseTopmost_ClosesInReverseOpenOrder()
        {
            var a = NewPopup("A");
            var b = NewPopup("B");
            a.Open();
            b.Open();
            Assert.AreSame(b, UiwModalPopupBase.Topmost);

            Assert.IsTrue(UiwModalPopupBase.CloseTopmost());
            Assert.IsFalse(b.IsOpen);
            Assert.IsTrue(a.IsOpen, "一次只关最上面那个");
            Assert.AreSame(a, UiwModalPopupBase.Topmost);

            Assert.IsTrue(UiwModalPopupBase.CloseTopmost());
            Assert.IsNull(UiwModalPopupBase.Topmost);
            Assert.IsFalse(UiwModalPopupBase.CloseTopmost(), "都关了：返回 false，宿主照常分派返回键");
        }

        [Test]
        public void Reopen_MovesToTop()
        {
            var a = NewPopup("A");
            var b = NewPopup("B");
            a.Open();
            b.Open();
            a.Open();
            Assert.AreSame(a, UiwModalPopupBase.Topmost);
            a.Close();
            Assert.AreSame(b, UiwModalPopupBase.Topmost);
            b.Close();
        }

        [Test]
        public void AnyClosed_FiresOnClose_NotOnRepeatedClose()
        {
            var a = NewPopup("A");
            int fired = 0;
            System.Action onClosed = () => fired++;
            UiwModalPopupBase.AnyClosed += onClosed;
            try
            {
                a.Open();
                a.Close();
                a.Close();   // 已关闭：无操作
                Assert.AreEqual(1, fired);
            }
            finally { UiwModalPopupBase.AnyClosed -= onClosed; }
        }

        [Test]
        public void DestroyedPopup_IsNotTopmost()
        {
            var a = NewPopup("A");
            a.Open();
            Object.DestroyImmediate(a.gameObject);
            Assert.IsNull(UiwModalPopupBase.Topmost);
        }
    }
}
