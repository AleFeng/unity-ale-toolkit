using System;
using System.Collections.Generic;
using Ale.GameplayTags;
using UnityEngine;

namespace Ale.UiMark
{
    /// <summary>
    /// UI 打点触发源（<see cref="UiMarker.triggers"/> 的元素，多态）。
    /// 组件启用时 <see cref="Begin"/> 记基线，之后每帧 <see cref="Check"/>；只认基线之后的变化，
    /// 所以预制体加载、对象池复用（都会重新启用组件）不会误报。
    /// </summary>
    [Serializable]
    public abstract class UiMarkTrigger
    {
        /// <summary>打点组件启用时调用：记下当前状态作为基线。</summary>
        public abstract void Begin(UiMarker owner);

        /// <summary>每帧调用：本帧是否触发。</summary>
        public abstract bool Check();
    }

    /// <summary>
    /// 触发源「激活状态」：盯 <see cref="target"/> 的 activeInHierarchy，由假变真（或由真变假）时触发。
    /// 目标可以是别的物体；不能是打点组件所在物体或它的父级（那时组件自己停了，看不到变化）——插件窗口盯它的内容根即可。
    /// </summary>
    [Serializable]
    public sealed class UiMarkActiveTrigger : UiMarkTrigger
    {
        [Tooltip("盯哪个物体的激活状态（activeInHierarchy）。不能是打点组件所在物体或它的父级。")]
        public GameObject target;

        [Tooltip("勾选 = 由未激活变为激活时触发；不勾 = 由激活变为未激活时触发。")]
        public bool whenActivated = true;

        private bool _last;

        public override void Begin(UiMarker owner) => _last = IsActive;

        public override bool Check()
        {
            bool now = IsActive;
            bool fired = now != _last && now == whenActivated;
            _last = now;
            return fired;
        }

        private bool IsActive => target && target.activeInHierarchy;
    }

    /// <summary>
    /// UI 打点组件：任一触发源触发时，经 <see cref="UiMarks.Report"/> 上报 <see cref="Key"/>。
    /// key 可写字符串或选 GameplayTag，两种写法的文本相同。
    /// </summary>
    [AddComponentMenu("Ale/UI Marker")]
    public class UiMarker : MonoBehaviour
    {
        public enum KeyType
        {
            String,
            GameplayTag,
        }

        [Tooltip("key 的写法：字符串，或从 GameplayTag 表里选。")]
        public KeyType keyType = KeyType.String;

        [Tooltip("上报的 key（字符串写法）。")]
        public string key;

        [Tooltip("上报的 key（GameplayTag 写法）。")]
        [GameplayTagField]
        public string tagKey;

        [Tooltip("只在游戏进行中上报（由宿主经 UiMarks.IsGameRunning 告知）。")]
        public bool onlyWhileGameRunning = true;

        [Tooltip("触发源：任一个触发就上报。")]
        [SerializeReference]
        public List<UiMarkTrigger> triggers = new List<UiMarkTrigger> { new UiMarkActiveTrigger() };

        /// <summary>按 <see cref="keyType"/> 取上报的 key。</summary>
        public string Key => keyType == KeyType.GameplayTag ? tagKey : key;

        private void OnEnable()
        {
            foreach (var t in triggers) t?.Begin(this);
        }

        private void LateUpdate()
        {
            bool fired = false;
            foreach (var t in triggers)
                if (t != null && t.Check()) fired = true;   // 每个都要查，各自更新基线
            if (fired) UiMarks.Report(Key, onlyWhileGameRunning);
        }
    }
}
