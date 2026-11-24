// 本组件是 TMP 专用的字体本地化事件：基类 LocalizedAssetEvent<> 与两个 LocalizedAsset<> 子类
// 都直接依赖 TMPro + Unity Localization，无法在缺任一包时提供退化实现，故整文件受双宏门控
// （与 LocalizedTextEvent 的整文件 #if ATK_LOCALIZATION 同一写法）。
// 引用方 LocalizedTextEvent 与宿主向导对本文件类型的引用亦均在 ATK_TMP 块内。
#if ATK_TMP && ATK_LOCALIZATION

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Localization;
using UnityEngine.Localization.Components;
using UnityEngine.Localization.Settings;
using TMPro;

namespace Ale.Toolkit.Runtime.UI
{
    /// <summary>
    /// 用于本地化 TextMeshPro 字体资源的 LocalizedAsset 封装类型。
    /// </summary>
    [Serializable]
    public class LocalizedTmpFont : LocalizedAsset<TMP_FontAsset> { }

    /// <summary>
    /// 用于本地化 TextMeshPro 字体材质预设的 LocalizedAsset 封装类型。
    /// </summary>
    [Serializable]
    public class LocalizedTmpFontMaterial : LocalizedAsset<Material> { }

    /// <summary>
    /// 用于本地化 TextMeshPro 字体资源的事件组件。
    /// 挂载在面板根节点，自动管理根节点及所有子节点的 TMP_Text 字体替换，
    /// 并与子节点的 <see cref="LocalizedTextEvent"/> 联动，避免语言切换时出现缺字。
    /// <para>子节点上另有字体事件时，那棵子树归它管（嵌套排除）。
    /// 勾选 <c>onlyUpdateDrivenText</c> 时只改 LocalizedTextEvent 驱动的文本，其余文本保持预制体里的字体与材质。</para>
    /// <para>参考 Fs.GameFramework.Common.LocalizationSystem.LocalizeTmpFontEvent。</para>
    /// </summary>
    [AddComponentMenu("Ale Toolkit/Localization/Localized Font Event")]
    [DisallowMultipleComponent]
    public class LocalizedFontEvent
        : LocalizedAssetEvent<TMP_FontAsset, LocalizedTmpFont, UnityEvent<TMP_FontAsset>>
    {
        [SerializeField, Tooltip("只改 LocalizedTextEvent 驱动的文本的字体与材质。不勾（默认）时，没挂文本事件的文本（代码写入的日期、数值等）也跟着语言换字体。")]
        private bool onlyUpdateDrivenText;

        [SerializeField, Tooltip("受控的 TMP_Text 组件列表（自动扫描子节点，不含嵌套字体事件的子树）。")]
        private List<TMP_Text> texts;

        [SerializeField, Tooltip("受控的 LocalizedTextEvent 组件列表（自动扫描子节点，不含嵌套字体事件的子树）。")]
        private List<LocalizedTextEvent> textEvents;

        [Header("Font Material")]
        [SerializeField, Tooltip("本地化材质预设资源引用。为空则不进行材质本地化。")]
        private LocalizedTmpFontMaterial fontMaterial = new LocalizedTmpFontMaterial();

        private TMP_FontAsset _fontCache;
        private Material      _materialCache;
        private string        _localeCodeMark;

        #region 生命周期


        protected override void OnEnable()
        {
            GetComponents();
            if (!fontMaterial.IsEmpty)
                fontMaterial.AssetChanged += HandleMaterialChanged;
            base.OnEnable();
        }

        protected override void OnDisable()
        {
            if (!fontMaterial.IsEmpty)
                fontMaterial.AssetChanged -= HandleMaterialChanged;
            base.OnDisable();
        }

        private void OnDestroy()
        {
            if (textEvents == null) return;
            foreach (var te in textEvents)
                if (te && te.FontEvent == this) te.BindFontEvent(null);
        }

        private void Reset()    => RefreshComponents();
        private void OnValidate() => RefreshComponents();


        #endregion

        #region 公开接口


        /// <summary>
        /// 刷新组件引用：重新扫描子节点，更新 texts / textEvents 列表并绑定/解绑关联。
        /// 可通过 Inspector 右键菜单手动触发，也可在编辑器脚本中调用（Wizard 在保存 Prefab 前调用）。
        /// </summary>
        [ContextMenu("Refresh Components")]
        public void RefreshComponents()
        {
            if (GetComponents())
            {
#if UNITY_EDITOR
                UnityEditor.EditorUtility.SetDirty(this);
#endif
            }
        }


        #endregion

        #region 字体更新


        protected override void UpdateAsset(TMP_FontAsset asset)
        {
            var localeCode   = LocalizationSettings.SelectedLocale?.Identifier.Code;
            bool fontChanged   = _fontCache != asset;
            bool localeChanged = _localeCodeMark != localeCode;

            if (!fontChanged && !localeChanged) return;

            // 换语言也派发：几种语言共用一个字体时，靠 Update Asset 事件刷新内容的监听者仍要收到通知。
            base.UpdateAsset(asset);

            _fontCache      = asset;
            _localeCodeMark = localeCode;

            if (textEvents != null && textEvents.Count > 0)
            {
                // 静态文本（无 TextEvent 驱动）立即应用字体。
                RefreshFont(includeDriven: false);

                // 被驱动文本：已加载的先清空再换字体，然后触发文本事件刷新内容。
                foreach (var te in textEvents)
                {
                    if (!te) continue;

                    // 被禁用的文本事件（如确认框显示原文时）、没有引用的不刷新内容，但字体也要换成当前语言的，否则原文可能缺字。
                    if (!te.enabled || te.StringReference == null)
                    {
                        ApplyFontTo(te.Text);
                        continue;
                    }

                    if (te.IsLoadingDone() && te.Text)
                    {
                        te.Text.text = string.Empty;
                        ApplyFontTo(te.Text);
                    }

                    te.RefreshStringAndUpdateMark();
                }
            }
            else
            {
                RefreshFont(includeDriven: true);
            }

            RefreshMaterial();
        }

        private void HandleMaterialChanged(Material material)
        {
            _materialCache = material;
            RefreshMaterial();
        }


        #endregion

        #region 辅助


        /// <summary>
        /// 对受控文本应用当前字体缓存。
        /// </summary>
        /// <param name="includeDriven">是否处理被 TextEvent 驱动的文本。</param>
        internal void RefreshFont(bool includeDriven = true)
        {
            if (texts == null || !_fontCache) return;
            foreach (var t in texts)
            {
                if (!t) continue;
                bool driven = textEvents != null && IsDriven(t);
                if (driven ? !includeDriven : onlyUpdateDrivenText) continue;
                t.font = _fontCache;
            }
        }

        /// <summary>仅对指定文本应用字体缓存，供 <see cref="LocalizedTextEvent"/> 调用。</summary>
        internal void ApplyFontTo(TMP_Text t)
        {
            if (!t || !_fontCache) return;
            t.font = _fontCache;
        }

        private void RefreshMaterial()
        {
            if (!_materialCache || texts == null) return;
            foreach (var t in texts)
                if (t && (!onlyUpdateDrivenText || IsDriven(t))) t.fontSharedMaterial = _materialCache;
        }

        private bool IsDriven(TMP_Text t)
        {
            if (textEvents == null) return false;
            foreach (var te in textEvents)
                if (te && te.Text == t) return true;
            return false;
        }

        /// <summary>扫描并更新 texts / textEvents 列表，绑定/解绑 TextEvent。</summary>
        private bool GetComponents()
        {
            bool dirty = false;

            // TMP_Text 列表
            var newTexts = CollectOwned<TMP_Text>();
            if (!ListEquals(newTexts, texts))
            {
                texts = newTexts;
                dirty = true;
            }

            // LocalizedTextEvent 列表
            var newEvents = CollectOwned<LocalizedTextEvent>();

            if (!ListEquals(newEvents, textEvents))
            {
                // 先解绑不再受控的旧事件（已改归嵌套字体事件的不动）
                if (textEvents != null)
                    foreach (var te in textEvents)
                        if (te && !newEvents.Contains(te) && te.FontEvent == this) te.BindFontEvent(null);

                textEvents = newEvents;
                dirty = true;
            }

            // 绑定（或重新绑定）当前受控的文本事件
            if (textEvents != null)
                foreach (var te in textEvents)
                    if (te) te.BindFontEvent(this);

            return dirty;
        }

        /// <summary>自身及子节点上、最近的字体事件是自身的组件（含未激活的）：嵌套字体事件的子树归它自己管。</summary>
        private List<T> CollectOwned<T>() where T : Component
        {
            var all    = GetComponentsInChildren<T>(true);
            var result = new List<T>(all.Length);
            foreach (var c in all)
                if (c && c.GetComponentInParent<LocalizedFontEvent>(true) == this) result.Add(c);
            return result;
        }

        private static bool ListEquals<T>(List<T> a, List<T> b)
        {
            if (a == null && b == null) return true;
            if (a == null || b == null) return false;
            if (a.Count != b.Count)    return false;
            for (int i = 0; i < a.Count; i++)
                if (!EqualityComparer<T>.Default.Equals(a[i], b[i])) return false;
            return true;
        }
        #endregion

    }
}

#endif
