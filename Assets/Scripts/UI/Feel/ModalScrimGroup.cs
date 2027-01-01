using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace RunningGame.UI
{
    /// <summary>
    /// 弹窗压暗层（Scrim）的 Unity 壳：在某个父容器下维护**一个共享的压暗层**，
    /// 让"这一组弹窗"共用同一块灰底。
    /// <para>
    /// <b>为什么必须是"外置"的共享层</b>（本组件存在的全部理由）：
    /// 场景里本来就有两种写法，效果天差地别 ——
    /// <list type="bullet">
    /// <item><description>
    /// <b>正确写法</b>（IntroCanvas）：灰底 <c>Scrim</c> 是卡片 <c>Panel_Intro</c> 的
    /// <b>平级兄弟</b>，不在被缩放的物体内部。卡片做 Q 弹缩放时，灰底纹丝不动，永远全屏铺满。
    /// </description></item>
    /// <item><description>
    /// <b>错误写法</b>（Panel_Pause）：灰底 <c>Scrim</c> 是 <c>Panel_Pause</c> 的
    /// <b>子物体</b>，而 <c>Panel_Pause</c> 整个挂着开合缩放过渡。
    /// 面板缩到 0.94 时，灰底跟着缩小 6%，四周就露出一圈没被压暗的原色。
    /// </description></item>
    /// </list>
    /// 所以本组件创建的灰底节点**永远建在弹窗外面**（弹窗的父容器里），
    /// 而且**自己绝不缩放**（不挂 <see cref="ButtonFeelPanel"/>、不写 localScale）。
    /// </para>
    /// <para>
    /// <b>生命周期规则</b>：
    /// 组内只要还有任何一个面板在场（<c>activeInHierarchy == true</c>，
    /// 含正在播 220 ms 关闭过渡的兄弟面板），压暗层就保持激活、保持目标浓度，
    /// 绝不淡出再淡入 —— 这样同组弹窗互切时灰底不会闪。
    /// 直到组内**最后一个**面板真正隐藏，压暗层才开始淡出。
    /// </para>
    /// <para>
    /// <b>与离场门禁的关系</b>：点 Resume / Back / Main Menu 之后，
    /// <see cref="ButtonExitGate"/> 会先等 0.35 s 让按钮回弹播完，
    /// 这期间面板还开着，灰底因此**保持 0.55 不动**；
    /// 0.35 s 之后面板才开始 220 ms 的关闭过渡，灰底再随面板生命周期同步淡出。
    /// 压暗层**完全不监听按钮 onClick**，所以不存在"淡出绑在点击瞬间"的问题。
    /// </para>
    /// <para>
    /// <b>节点规范</b>：名字固定叫 <c>ModalScrim</c>（不带 "Button"），
    /// 锚点拉满父容器、<c>localScale</c> 恒为 (1,1,1)、纯黑无贴图。
    /// 全部运行时装配，不改场景文件、不改 prefab。
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ModalScrimGroup : MonoBehaviour
    {
        /// <summary>压暗层节点的名字。刻意不带 "Button"，避免被按钮手感相关逻辑误认。</summary>
        public const string ScrimObjectName = "ModalScrim";

        /// <summary>老式"塞在面板里面"的灰底节点名字（只在运行时禁用，不改场景文件）。</summary>
        public const string LegacyScrimName = "Scrim";

        [Header("压暗层所在容器")]
        [Tooltip("压暗层建在谁下面。运行时由 Attach 解析，一般不需要手填。")]
        public RectTransform container;

        [Header("压暗参数")]
        [Tooltip("目标透明度。与场景里本来就正确的那块灰底完全一致。")]
        public float targetAlpha = ButtonFeelDefaults.ScrimAlpha;

        [Tooltip("淡入时长（秒）。")]
        public float fadeInDuration = ButtonFeelDefaults.ScrimFadeInDuration;

        [Tooltip("淡出时长（秒），与面板关闭时长同步。")]
        public float fadeOutDuration = ButtonFeelDefaults.ScrimFadeOutDuration;

        /// <summary>纯 C# 内核：真正的计时与状态都在它里面，可被 EditMode 单测直接驱动。</summary>
        private readonly ModalScrimCore _core = new ModalScrimCore();

        /// <summary>本组的所有弹窗面板（运行时注册）。</summary>
        private readonly List<GameObject> _panels = new List<GameObject>();

        /// <summary>压暗层节点。</summary>
        private GameObject _scrimObject;

        /// <summary>压暗层的 RectTransform。</summary>
        private RectTransform _scrimRect;

        /// <summary>压暗层的 Image。</summary>
        private Image _scrimImage;

        /// <summary>是否已完成初始化。</summary>
        private bool _initialized;

        /// <summary>
        /// 每帧步长的来源（可选）。
        /// <para>
        /// 为 null 时使用 <c>Time.unscaledDeltaTime</c>：暂停菜单 / 结算面板都是 timeScale = 0，
        /// 用受缩放影响的时间会永远淡不出去。
        /// 暴露成可注入的属性，是为了让 EditMode 单元测试能用**可控时钟**驱动真实的每帧路径
        /// （与 <see cref="ButtonExitGateCore"/> 同一思路）。
        /// </para>
        /// </summary>
        public System.Func<float> DeltaTimeOverride;

        /// <summary>压暗层节点（供外部与测试查看）。</summary>
        public GameObject ScrimObject { get { return _scrimObject; } }

        /// <summary>压暗层的 RectTransform（供外部与测试查看）。</summary>
        public RectTransform ScrimRect { get { return _scrimRect; } }

        /// <summary>压暗层的 Image（供外部与测试查看）。</summary>
        public Image ScrimImage { get { return _scrimImage; } }

        /// <summary>压暗层当前的 alpha（供外部与测试查看）。</summary>
        public float CurrentAlpha { get { return _core.Alpha; } }

        /// <summary>纯 C# 内核（供外部与测试查看）。</summary>
        public ModalScrimCore Core { get { return _core; } }

        /// <summary>本组已注册的面板数量。</summary>
        public int PanelCount { get { return _panels.Count; } }

        /// <summary>
        /// 装配一个压暗层组：建好压暗层节点、注册本组面板、禁用面板里那块老灰底、
        /// 并把兄弟顺序整理成"背景内容 → 压暗层 → 本组弹窗"。
        /// </summary>
        /// <param name="container">压暗层所在的父容器；为 null 时按面板的最近公共父节点自动解析。</param>
        /// <param name="disableLegacyScrims">是否禁用面板内部那块老式灰底（防止两层 0.55 叠成近黑）。</param>
        /// <param name="panels">本组的面板。</param>
        /// <returns>装配好的组；容器解析不出来时返回 null。</returns>
        public static ModalScrimGroup Attach(RectTransform container, bool disableLegacyScrims, params GameObject[] panels)
        {
            if (container == null) container = FindCommonParent(panels);
            if (container == null) return null;

            var group = container.gameObject.GetComponent<ModalScrimGroup>();
            if (group == null) group = container.gameObject.AddComponent<ModalScrimGroup>();
            group.Initialize(container, disableLegacyScrims, panels);
            return group;
        }

        /// <summary>
        /// 找一个能同时装下这些面板的最近公共父节点。
        /// <para>
        /// 暂停组：Panel_Pause 与 Panel_Options 的公共父节点 = PauseCanvas；
        /// 主页组：Panel_LevelSelect 与 Panel_Options 的公共父节点 = TitleRoot；
        /// 结算组：ResultPanel 的父节点 = Canvas。
        /// </para>
        /// </summary>
        /// <param name="panels">候选面板。</param>
        /// <returns>公共父节点（是 RectTransform 时）；找不到时返回 null。</returns>
        public static RectTransform FindCommonParent(params GameObject[] panels)
        {
            if (panels == null || panels.Length == 0) return null;

            Transform candidate = null;
            for (int i = 0; i < panels.Length; i++)
            {
                if (panels[i] == null) continue;
                Transform parent = panels[i].transform.parent;
                if (parent == null) continue;
                candidate = parent;
                break;
            }
            if (candidate == null) return null;

            while (candidate != null)
            {
                bool all = true;
                for (int i = 0; i < panels.Length; i++)
                {
                    if (panels[i] == null) continue;
                    if (!IsAncestorOf(candidate, panels[i].transform))
                    {
                        all = false;
                        break;
                    }
                }
                if (all) return candidate as RectTransform;
                candidate = candidate.parent;
            }
            return null;
        }

        /// <summary>判断 ancestor 是否是 node 的祖先（含 node 自身所在的那一层）。</summary>
        private static bool IsAncestorOf(Transform ancestor, Transform node)
        {
            if (ancestor == null || node == null) return false;
            Transform t = node.parent;
            while (t != null)
            {
                if (t == ancestor) return true;
                t = t.parent;
            }
            return false;
        }

        /// <summary>
        /// 按规范创建压暗层节点。
        /// <para>
        /// 规范（与场景里本来就正确的那块灰底对齐）：
        /// 名字 <c>ModalScrim</c>、锚点拉满父容器、<c>sizeDelta</c> 为 0、
        /// <c>anchoredPosition</c> 为 0、<c>localScale</c> 恒为 (1,1,1)、
        /// 纯黑 <c>Color(0,0,0,0.55)</c>、<c>raycastTarget</c> 为 true、无贴图。
        /// </para>
        /// <para>
        /// 创建后**不**挂任何开合过渡组件，也**不**写 localScale ——
        /// 压暗层永远不参与缩放，这是它能铺满屏幕的前提。
        /// </para>
        /// </summary>
        /// <param name="parent">父容器。</param>
        /// <param name="nodeName">节点名。</param>
        /// <returns>新建的节点。</returns>
        public static GameObject CreateScrimObject(RectTransform parent, string nodeName)
        {
            var go = new GameObject(nodeName, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 0f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            rt.localScale = Vector3.one;

            var img = go.AddComponent<Image>();
            img.color = new Color(0f, 0f, 0f, ButtonFeelDefaults.ScrimAlpha);
            img.raycastTarget = true;

            return go;
        }

        /// <summary>
        /// 初始化：注册面板、建压暗层节点、禁用老灰底、整理兄弟顺序。
        /// </summary>
        private void Initialize(RectTransform target, bool disableLegacyScrims, GameObject[] panels)
        {
            if (_initialized) return;

            container = target;

            _core.TargetAlpha = targetAlpha;
            _core.FadeInDuration = fadeInDuration;
            _core.FadeOutDuration = fadeOutDuration;

            if (panels != null)
            {
                for (int i = 0; i < panels.Length; i++) Register(panels[i]);
            }

            _scrimObject = CreateScrimObject(container, ScrimObjectName);
            _scrimRect = _scrimObject.GetComponent<RectTransform>();
            _scrimImage = _scrimObject.GetComponent<Image>();

            // 起始状态：完全不显示。真正要不要亮由核心根据"组内有没有面板"决定。
            _scrimObject.SetActive(false);

            if (disableLegacyScrims)
            {
                for (int i = 0; i < _panels.Count; i++) DisableLegacyScrim(_panels[i]);
            }

            ApplySiblingOrder();

            _initialized = true;
        }

        /// <summary>
        /// 注册本组的一个面板。重复注册同一个面板是安全的（幂等，不会重复计数）。
        /// </summary>
        /// <param name="panel">面板 GameObject。</param>
        public void Register(GameObject panel)
        {
            if (panel == null) return;
            if (_panels.Contains(panel)) return;
            _panels.Add(panel);
        }

        /// <summary>
        /// 禁用面板内部那块"老式灰底"（只改运行时实例，**不改场景文件**）。
        /// <para>
        /// 必须禁用：老灰底与新灰底都是 0.55，两层叠在一起会变成约 80% 的黑。
        /// 只在**本组面板的直接子物体**里找名字叫 "Scrim" 的节点，
        /// 因此别处（例如 Clue 提示页 IntroCanvas 里那块本来就没问题的灰底）不受影响。
        /// </para>
        /// </summary>
        /// <param name="panel">面板 GameObject。</param>
        private static void DisableLegacyScrim(GameObject panel)
        {
            if (panel == null) return;
            Transform legacy = panel.transform.Find(LegacyScrimName);
            if (legacy == null) return;

            var img = legacy.GetComponent<Image>();
            if (img != null) img.enabled = false;
            legacy.gameObject.SetActive(false);
        }

        /// <summary>
        /// 整理兄弟顺序：<b>背景内容 → 压暗层 → 本组弹窗</b>。
        /// <para>
        /// - 本组所有弹窗都在压暗层<b>上面</b>：不会被二次压暗，鼠标也不会穿透灰底点到后面；
        /// - 所有非弹窗内容（背景图、菜单层、标题、版本号等）都在压暗层<b>下面</b>：统一被压暗。
        /// </para>
        /// </summary>
        private void ApplySiblingOrder()
        {
            if (container == null || _scrimRect == null) return;

            int childCount = container.childCount;
            var leading = new List<Transform>(childCount);
            var panelRects = new List<Transform>(_panels.Count);

            for (int i = 0; i < childCount; i++)
            {
                Transform child = container.GetChild(i);
                if (child == _scrimRect) continue;
                if (IsRegisteredPanel(child)) panelRects.Add(child);
                else leading.Add(child);
            }

            int index = 0;
            for (int i = 0; i < leading.Count; i++)
            {
                leading[i].SetSiblingIndex(index);
                index++;
            }

            _scrimRect.SetSiblingIndex(index);
            index++;

            for (int i = 0; i < panelRects.Count; i++)
            {
                panelRects[i].SetSiblingIndex(index);
                index++;
            }
        }

        /// <summary>某个子节点是不是本组注册的面板。</summary>
        private bool IsRegisteredPanel(Transform child)
        {
            for (int i = 0; i < _panels.Count; i++)
            {
                GameObject p = _panels[i];
                if (p == null) continue;
                if (p.transform == child) return true;
            }
            return false;
        }

        /// <summary>组内是否还有面板在场（含正在播关闭过渡、尚未真正隐藏的兄弟面板）。</summary>
        private bool AnyPanelVisible()
        {
            for (int i = 0; i < _panels.Count; i++)
            {
                GameObject p = _panels[i];
                if (p == null) continue;
                if (p.activeInHierarchy) return true;
            }
            return false;
        }

        /// <summary>
        /// 推进一帧。Unity 壳用 <c>Time.unscaledDeltaTime</c> 调用；
        /// EditMode 测试可以直接调用本方法喂确定步长（可控时钟）。
        /// </summary>
        /// <param name="dt">本帧经过的秒数。</param>
        public void Tick(float dt)
        {
            if (!_initialized) return;
            AdvanceScrim(dt, AnyPanelVisible());
        }

        /// <summary>每帧推进：完全空闲时（没有面板在场、压暗层也已收起）什么都不做。</summary>
        private void Update()
        {
            if (!_initialized) return;

            bool any = AnyPanelVisible();
            if (!any && !_core.ShouldBeActive) return;

            AdvanceScrim(GetDeltaTime(), any);
        }

        /// <summary>
        /// 取本帧步长：默认用 unscaled 时间（暂停 / 结算面板都是 timeScale = 0，
        /// 用受缩放影响的时间会永远淡不出去）；测试可注入可控步长。
        /// </summary>
        private float GetDeltaTime()
        {
            if (DeltaTimeOverride != null) return DeltaTimeOverride();
            return Time.unscaledDeltaTime;
        }

        /// <summary>推进核心并把结果写到压暗层节点上。</summary>
        private void AdvanceScrim(float dt, bool anyPanelVisible)
        {
            _core.Advance(dt, anyPanelVisible);
            ApplyCoreToScrim();
        }

        /// <summary>把核心状态写到压暗层节点：激活状态、颜色 alpha、鼠标拦截。</summary>
        private void ApplyCoreToScrim()
        {
            if (_scrimObject == null) return;

            if (_scrimObject.activeSelf != _core.ShouldBeActive)
                _scrimObject.SetActive(_core.ShouldBeActive);

            if (_scrimImage == null) return;

            Color c = _scrimImage.color;
            if (c.r != 0f || c.g != 0f || c.b != 0f || !Mathf.Approximately(c.a, _core.Alpha))
                _scrimImage.color = new Color(0f, 0f, 0f, _core.Alpha);

            if (_scrimImage.raycastTarget != _core.ShouldRaycast)
                _scrimImage.raycastTarget = _core.ShouldRaycast;
        }

        /// <summary>
        /// 被停用 / 场景卸载时安全清理：复位核心并把压暗层彻底收掉，
        /// 绝不让新场景残留一层关不掉的半透明黑。
        /// </summary>
        private void OnDisable()
        {
            _core.Reset();

            if (_scrimObject == null) return;

            if (_scrimImage != null)
            {
                _scrimImage.raycastTarget = false;
                _scrimImage.color = new Color(0f, 0f, 0f, 0f);
            }
            _scrimObject.SetActive(false);
        }
    }
}
