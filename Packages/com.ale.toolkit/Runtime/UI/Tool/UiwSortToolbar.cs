#if ATK_TMP
using UiText = TMPro.TMP_Text;
using UiDropdown = TMPro.TMP_Dropdown;
#else
using UiText = UnityEngine.UI.Text;
using UiDropdown = UnityEngine.UI.Dropdown;
#endif

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Ale.Toolkit.Runtime.UI
{
    /// <summary>
    /// 排序整理栏（MonoBehaviour）。封装 排序条件下拉 + 升降序切换 + 自动整理按钮 三个控件，
    /// 通过 <see cref="OnSortChanged"/> / <see cref="OnAutoSort"/> 通知宿主。与具体系统解耦：
    /// 宿主传入排序项显示名、订阅事件后把下标映射回字段并执行排序。供各系统列表视图共用。
    /// </summary>
    public class UiwSortToolbar : MonoBehaviour
    {
        [Header("排序整理")]
        [Tooltip("排序条件下拉框。")]
        public UiDropdown    sortDropdown;
        [Tooltip("升序/降序切换按钮。")]
        public Button        sortDirectionButton;
        [Tooltip("升序/降序按钮上的文本组件。")]
        public UiText sortDirectionLabel;
        [Tooltip("自动整理按钮。")]
        public Button        autoSortButton;
        [Tooltip("升序显示文本。")]
        public TextValue     ascText  = new TextValue("升序");
        [Tooltip("降序显示文本。")]
        public TextValue     descText = new TextValue("降序");

        /// <summary>排序条件 / 方向变化事件。参数为（下拉下标, 是否升序）。</summary>
        public event Action<int, bool> OnSortChanged;
        /// <summary>自动整理按钮点击事件。</summary>
        public event Action            OnAutoSort;

        private int  _index;
        private bool _ascending; // 只经 SetOptions 填充时默认降序（与原仓库 UI 行为一致）
        // 各排序条件配置的方向（经 SetSortPriorities 填充时才有）：初始与切换条件时取它。
        private List<bool> _defaultAscending;

        /// <summary>当前选中的排序条件下标。</summary>
        public int  SortIndex => _index;
        /// <summary>当前是否升序。</summary>
        public bool Ascending => _ascending;

        private void Awake()
        {
            if (sortDropdown)        sortDropdown.onValueChanged.AddListener(HandleDropdown);
            if (sortDirectionButton) sortDirectionButton.onClick.AddListener(HandleToggleDirection);
            if (autoSortButton)      autoSortButton.onClick.AddListener(() => OnAutoSort?.Invoke());
        }

        /// <summary>
        /// 设置排序条件下拉项（显示名）。重置选中为第 0 项；无项时隐藏下拉与升降序按钮。
        /// 只给显示名时不知道各条件的方向，升降序保持当前值（初始降序）。
        /// </summary>
        public void SetOptions(IReadOnlyList<string> displayNames)
        {
            _defaultAscending = null;
            ApplyOptions(displayNames);
        }

        private void ApplyOptions(IReadOnlyList<string> displayNames)
        {
            bool has = displayNames != null && displayNames.Count > 0;

            if (sortDropdown)
            {
                sortDropdown.ClearOptions();
                sortDropdown.gameObject.SetActive(has);
            }
            if (sortDirectionButton) sortDirectionButton.gameObject.SetActive(has);
            if (!has) return;

            var options = new List<UiDropdown.OptionData>(displayNames.Count);
            foreach (var n in displayNames)
                options.Add(new UiDropdown.OptionData(n));
            sortDropdown.AddOptions(options);

            _index = 0;
            ResetDirectionToDefault();
            sortDropdown.value = _index;     // 与原 BuildSortDropdown 行为一致（可能触发一次排序）
            UpdateDirectionLabel();
        }

        /// <summary>
        /// 用一组排序条件（<see cref="SortPriority"/>）填充下拉项：显示名经 <paramref name="optionOf"/> 取对应
        /// 「整理选项」的内置 <see cref="SortOption.displayName"/>（<see cref="SortOption.ResolveDisplayName"/>，
        /// 无则用字段名本身）。是 <see cref="SetOptions"/> 的便捷封装，把「排序条件 → 显示名」的解析收拢在本组件内。
        /// 升降序初始取第 0 项配置的方向，切换下拉项时回到该项配置的方向（2.1.0）。
        /// </summary>
        /// <param name="priorities">排序条件列表。</param>
        /// <param name="optionOf">字段 → 整理选项 的解析委托（由宿主提供，通常来自数据库）；为空则一律用字段名本身。</param>
        public void SetSortPriorities(IReadOnlyList<SortPriority> priorities, Func<string, SortOption> optionOf)
        {
            if (priorities == null || priorities.Count == 0)
            {
                SetOptions(null);
                return;
            }

            var names = new List<string>(priorities.Count);
            _defaultAscending = new List<bool>(priorities.Count);
            foreach (var sp in priorities)
            {
                _defaultAscending.Add(sp.ascending);
                string displayName = sp.field;
                if (optionOf != null)
                {
                    string n = optionOf(sp.field)?.ResolveDisplayName(null);
                    if (!string.IsNullOrEmpty(n)) displayName = n;
                }
                names.Add(displayName);
            }
            ApplyOptions(names);
        }

        private void HandleDropdown(int index)
        {
            _index = index;
            ResetDirectionToDefault();
            UpdateDirectionLabel();
            OnSortChanged?.Invoke(_index, _ascending);
        }

        /// <summary>经 <see cref="SetSortPriorities"/> 填充时，方向回到当前条件配置的升降序。</summary>
        private void ResetDirectionToDefault()
        {
            if (_defaultAscending != null && _index >= 0 && _index < _defaultAscending.Count)
                _ascending = _defaultAscending[_index];
        }

        private void HandleToggleDirection()
        {
            _ascending = !_ascending;
            UpdateDirectionLabel();
            OnSortChanged?.Invoke(_index, _ascending);
        }

        private void UpdateDirectionLabel()
        {
            if (sortDirectionLabel) sortDirectionLabel.text = (_ascending ? ascText : descText).ResolveText();
        }
    }
}
