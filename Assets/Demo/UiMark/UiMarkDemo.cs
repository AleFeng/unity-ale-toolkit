using Ale.UiMark;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UI 打点示例（Assets/Demo/UiMark/UiMarkDemo.unity）：
/// 「开关面板」让场景里的打点组件盯的面板由假变真（激活状态触发源）；「代码上报」走 UiMarks.Report；
/// 「生成」实例化一个自带打点、内容根已激活的预制体（不应上报），「回收 / 复用」把它停用再启用（不应上报），
/// 「开关实例内容」才让它上报；「游戏进行中」模拟宿主的过滤，关掉后两种都不报。
/// </summary>
public class UiMarkDemo : MonoBehaviour
{
    public GameObject panel;
    public UiMarker itemPrefab;
    public Transform itemParent;
    public Toggle gameRunning;
    public Text log;

    private UiMarker _item;

    private void OnEnable()
    {
        UiMarks.Reported += OnReported;
        UiMarks.IsGameRunning = () => gameRunning == null || gameRunning.isOn;
    }

    private void OnDisable()
    {
        UiMarks.Reported -= OnReported;
        UiMarks.IsGameRunning = null;
    }

    public void TogglePanel() => panel.SetActive(!panel.activeSelf);

    public void ReportByCode() => UiMarks.Report("UI.Demo.Code");

    public void Spawn()
    {
        if (!_item) _item = Instantiate(itemPrefab, itemParent);
    }

    public void Recycle()
    {
        if (_item) _item.gameObject.SetActive(!_item.gameObject.activeSelf);
    }

    public void ToggleItemContent()
    {
        if (!_item) return;
        var content = _item.transform.GetChild(0).gameObject;
        content.SetActive(!content.activeSelf);
    }

    private void OnReported(string key)
    {
        if (log) log.text = $"[{Time.frameCount}] {key}\n{log.text}";
    }
}
