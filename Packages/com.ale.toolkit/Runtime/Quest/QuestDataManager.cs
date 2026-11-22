using System.Collections.Generic;
using Ale.Toolkit.Runtime;

namespace Ale.Quest
{
    /// <summary>
    /// 任务数据管理器：登记任务库，按 id 跨库查任务定义。同 id 先登记的库优先。
    /// 任务库由宿主显式 <see cref="Register"/>（任务数据通常由宿主的配置表导入，不走 Resources 自动加载）。
    /// </summary>
    public class QuestDataManager : ToolkitSingleton<QuestDataManager>
    {
        private readonly List<QuestDatabase> _databases = new List<QuestDatabase>();
        private readonly List<QuestDefinition> _quests = new List<QuestDefinition>();
        private readonly Dictionary<string, QuestDefinition> _byId = new Dictionary<string, QuestDefinition>();
        private bool _indexDirty = true;

        public IReadOnlyList<QuestDatabase> Databases => _databases;

        public void Register(QuestDatabase database)
        {
            if (!database || _databases.Contains(database)) return;
            _databases.Add(database);
            _indexDirty = true;
        }

        public void Unregister(QuestDatabase database)
        {
            if (database && _databases.Remove(database)) _indexDirty = true;
        }

        public void ClearDatabases()
        {
            _databases.Clear();
            _indexDirty = true;
        }

        /// <summary>库内容改过之后（如编辑器里重新导入）调用，重建索引。</summary>
        public void InvalidateIndex() => _indexDirty = true;

        /// <summary>按 id 取任务定义；没有返回 null。</summary>
        public QuestDefinition GetQuest(string questId)
        {
            if (string.IsNullOrEmpty(questId)) return null;
            EnsureIndex();
            return _byId.TryGetValue(questId, out var q) ? q : null;
        }

        /// <summary>全部任务定义（库登记顺序 → 库内顺序，同 id 只留先登记的）。</summary>
        public IReadOnlyList<QuestDefinition> Quests
        {
            get { EnsureIndex(); return _quests; }
        }

        private void EnsureIndex()
        {
            if (!_indexDirty) return;
            _indexDirty = false;
            _quests.Clear();
            _byId.Clear();
            foreach (var db in _databases)
            {
                if (!db) continue;
                foreach (var q in db.Quests)
                {
                    if (q == null || string.IsNullOrEmpty(q.id) || _byId.ContainsKey(q.id)) continue;
                    q.Normalize();   // 运行时按定义推进，要求字段都不为 null
                    _byId[q.id] = q;
                    _quests.Add(q);
                }
            }
        }
    }
}
