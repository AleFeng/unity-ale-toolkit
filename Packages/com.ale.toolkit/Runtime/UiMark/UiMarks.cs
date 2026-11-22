using System;
using UnityEngine;

namespace Ale.UiMark
{
    /// <summary>
    /// UI 打点的上报口：<see cref="UiMarker"/> 组件与代码（「代码」触发源）都经 <see cref="Report"/> 上报，
    /// 宿主订阅 <see cref="Reported"/> 做记录（记不记、记几次、进不进存档都由宿主定）。
    /// </summary>
    public static class UiMarks
    {
        /// <summary>
        /// 宿主告诉打点「现在是不是游戏进行中」（标题界面、读档初始化、隔离回放这些时候返回 false）。
        /// 未接线时视为进行中。
        /// </summary>
        public static Func<bool> IsGameRunning;

        /// <summary>上报了一个 key。</summary>
        public static event Action<string> Reported;

        /// <summary>当前是否算游戏进行中。</summary>
        public static bool GameRunning => IsGameRunning == null || IsGameRunning();

        /// <summary>
        /// 上报 <paramref name="key"/>。<paramref name="onlyWhileGameRunning"/> 为 true 时，不在游戏进行中就不报。
        /// 返回是否上报了。
        /// </summary>
        public static bool Report(string key, bool onlyWhileGameRunning = true)
        {
            if (string.IsNullOrEmpty(key) || (onlyWhileGameRunning && !GameRunning)) return false;
            Reported?.Invoke(key);
            return true;
        }

        // 关闭 Domain Reload 时静态状态会跨播放残留
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            IsGameRunning = null;
            Reported = null;
        }
    }
}
