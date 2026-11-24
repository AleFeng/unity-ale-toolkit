#if ATK_TMP && ATK_LOCALIZATION
using System.Collections.Generic;
using System.Reflection;
using Ale.Toolkit.Runtime.UI;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace Ale.Toolkit.Tests
{
    /// <summary>
    /// 本地化字体事件：嵌套字体事件的子树归它自己管；「只改受驱动文本」开关决定没挂文本事件的文本换不换字体；
    /// 被禁用的文本事件所驱动的文本也换字体；文本事件的 StringReference 为空时设引用不报错。
    /// </summary>
    public class LocalizedFontEventTests
    {
        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        private readonly List<Object> _created = new List<Object>();
        private readonly List<TMP_FontAsset> _fontCopies = new List<TMP_FontAsset>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in _created) if (o) Object.DestroyImmediate(o);
            _created.Clear();
            // 副本的 OnDestroy 会销毁它引用的贴图与材质，那是原字库的资源：先断开再销毁
            foreach (var f in _fontCopies)
            {
                if (!f) continue;
                f.atlasTextures = null;
                f.material      = null;
                Object.DestroyImmediate(f);
            }
            _fontCopies.Clear();
        }

        private GameObject Make(string name, Transform parent = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            if (parent) go.transform.SetParent(parent, false);
            else
            {
                // 根节点不激活：文本事件是 [ExecuteAlways]，激活时一加上就向 LocalizationSettings 注册，测试工程没有它会报错
                go.SetActive(false);
                _created.Add(go);
            }
            return go;
        }

        private TMP_Text Text(string name, Transform parent) => Make(name, parent).AddComponent<TextMeshProUGUI>();

        private LocalizedTextEvent Driven(string name, Transform parent)
        {
            var te = Text(name, parent).gameObject.AddComponent<LocalizedTextEvent>();
            te.RefreshComponents();
            return te;
        }

        /// <summary>
        /// 与 <paramref name="current"/> 不同的字库：复制一份放在内存里。批处理模式下内置字体没有字形数据、现建不了；
        /// 直接用工程里的字库资源，赋给文本后会被重新序列化存回磁盘。
        /// </summary>
        private TMP_FontAsset OtherFont(TMP_FontAsset current)
        {
            // 根节点没激活，TMP 的 Awake 没跑，文本上可能还没有字库
            var source = current ? current : TMP_Settings.defaultFontAsset;
            if (!source) Assert.Ignore("没有默认 TMP 字库");
            var font = Object.Instantiate(source);
            _fontCopies.Add(font);
            return font;
        }

        private static T Get<T>(object target, string field) =>
            (T)target.GetType().GetField(field, Private).GetValue(target);

        private static void Set(object target, string field, object value) =>
            target.GetType().GetField(field, Private).SetValue(target, value);

        [Test]
        public void NestedFontEventSubtree_IsOwnedByNestedEvent()
        {
            var root    = Make("Root");
            var outerTe = Driven("Outer", root.transform);
            var panel   = Make("Panel", root.transform);
            var innerTe = Driven("Inner", panel.transform);

            var outer = root.AddComponent<LocalizedFontEvent>();
            outer.RefreshComponents();
            var inner = panel.AddComponent<LocalizedFontEvent>();
            inner.RefreshComponents();
            outer.RefreshComponents(); // 外层先收进过 Inner，重扫后要交还给内层，且不能把内层的绑定解掉

            CollectionAssert.AreEqual(new[] { outerTe.GetComponent<TMP_Text>() }, Get<List<TMP_Text>>(outer, "texts"));
            CollectionAssert.AreEqual(new[] { outerTe }, Get<List<LocalizedTextEvent>>(outer, "textEvents"));
            CollectionAssert.AreEqual(new[] { innerTe }, Get<List<LocalizedTextEvent>>(inner, "textEvents"));
            Assert.AreSame(outer, Get<LocalizedFontEvent>(outerTe, "_fontEvent"));
            Assert.AreSame(inner, Get<LocalizedFontEvent>(innerTe, "_fontEvent"));
        }

        [TestCase(true, false)]
        [TestCase(false, true)]
        public void OnlyUpdateDrivenText_DecidesStaticTextFont(bool onlyDriven, bool staticChanged)
        {
            var root   = Make("Root");
            var driven = Driven("Driven", root.transform);
            var stat   = Text("Static", root.transform);
            var fe     = root.AddComponent<LocalizedFontEvent>();
            Set(fe, "onlyUpdateDrivenText", onlyDriven);
            fe.RefreshComponents();

            var font = OtherFont(stat.font);
            Set(fe, "_fontCache", font);
            typeof(LocalizedFontEvent).GetMethod("RefreshFont", Private).Invoke(fe, new object[] { true });

            Assert.AreSame(font, driven.GetComponent<TMP_Text>().font);
            Assert.AreEqual(staticChanged, stat.font == font);
        }

        [Test]
        public void DisabledTextEvent_StillGetsFontOnUpdate()
        {
            var root = Make("Root");
            var te   = Driven("Raw", root.transform);
            te.enabled = false; // 如确认框显示原文时
            var fe = root.AddComponent<LocalizedFontEvent>();
            fe.RefreshComponents();

            var font = OtherFont(te.GetComponent<TMP_Text>().font);
            typeof(LocalizedFontEvent).GetMethod("UpdateAsset", Private).Invoke(fe, new object[] { font });

            Assert.AreSame(font, te.GetComponent<TMP_Text>().font);
        }

        [Test]
        public void SetReference_WithNullStringReference_CreatesOne()
        {
            var te = Driven("Text", Make("Root").transform);
            te.StringReference = null;

            Assert.DoesNotThrow(() => te.SetReference("Table", "Key"));
            Assert.IsNotNull(te.StringReference);
            Assert.AreEqual("Table", te.StringReference.TableReference.TableCollectionName);
        }
    }
}
#endif
