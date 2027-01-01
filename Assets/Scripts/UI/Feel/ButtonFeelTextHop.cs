using UnityEngine;
using UnityEngine.UI;

namespace RunningGame.UI
{
    /// <summary>
    /// 按钮文字二次跳（方案 C）：按下后文字延后鼓一下再落回原样。
    /// <para>
    /// 与 <see cref="ButtonFeel"/> 的分工是互不重叠的两块表现层：
    /// <see cref="ButtonFeel"/> 写的是**按钮自身** RectTransform 的 localScale 与 localEulerAngles.z，
    /// 本组件只写**被跳节点自己的** RectTransform 的 localScale，两者不抢同一个 Transform。
    /// </para>
    /// <para>
    /// 跳动目标可以是多个：一个按钮的标签经常由多张贴图拼成（例如「LEVEL」+「1」两张图一起跳）。
    /// 所有目标共用同一个缩放系数 k，但各自的基准缩放不同：写入值 = 各自基准 × 同一个 k。
    /// </para>
    /// <para>
    /// 本工程的按钮标签是 sprite 贴图、不是文本组件，所以「文字」在本工程指的是**标签贴图节点**：
    /// 直接子节点里名字以 GameUI_ 开头、且不以 Mark / Face 结尾、带 Graphic 组件的节点。
    /// 若将来标签换成真正的文本组件，则文本节点优先（与 T-0103 的旧行为一致）。
    /// </para>
    /// <para>
    /// 时序按 approval.md §2.3：按下后延迟 <see cref="ButtonFeelDefaults.TextHopDelay"/> 秒，
    /// 再用 <see cref="ButtonFeelCurves.TextHop"/> 这条钟形曲线在
    /// <see cref="ButtonFeelDefaults.TextHopDuration"/> 秒内把缩放从基准推到
    /// <see cref="ButtonFeelDefaults.TextHopPeak"/> 再落回基准。
    /// </para>
    /// <para>
    /// 全部时间使用 Time.unscaledDeltaTime：工程里 Panel_Pause / Panel_Options / Panel_Intro /
    /// ResultPanel 四个面板处于 timeScale = 0，用受缩放影响的时间会让文字在暂停面板里彻底不动。
    /// 本组件因此不用协程、不用 Time.time，只在 Update 里自己累加 unscaled 步长。
    /// </para>
    /// <para>
    /// 所有手感数字一律取自 <see cref="ButtonFeelDefaults"/>（approval.md §2.3 是唯一权威），
    /// 本文件内不出现任何调参字面量。
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ButtonFeelTextHop : MonoBehaviour
    {
        /// <summary>
        /// 驱动本组件的按钮反馈主组件。
        /// 为空时在 Awake 里用 GetComponentInParent 向父级查找（即把本组件挂在按钮节点上）。
        /// </summary>
        public ButtonFeel feel;

        /// <summary>
        /// 被跳动的文字节点（RectTransform）。显式指定时只跳这一个节点。
        /// 为空时在 Awake 里自动解析：先找子树里的文本组件节点，
        /// 找不到就退回标签贴图节点（见 <see cref="includeLabelSprites"/>）。
        /// 自动解析的结果不会写回本字段——本组件支持多个跳动目标，
        /// 本字段只表示「人工指定的那一个」。
        /// </summary>
        public RectTransform textTarget;

        /// <summary>
        /// 没有文字节点时，改为跳标签贴图节点。
        /// 本工程 22 个按钮的标签都是 sprite 贴图而不是文本组件，因此本开关默认开启；
        /// 关掉它就退回「只跳文本节点」的行为（没有文本节点时组件空转、不写任何缩放）。
        /// </summary>
        public bool includeLabelSprites = true;

        /// <summary>
        /// 是否在按下时触发一次文字跳。E′ 默认开启（方案 C 就是「按下后蹦一下」）。
        /// </summary>
        public bool playOnPress = true;

        /// <summary>
        /// 是否在松开时再触发一次文字跳。E′ 默认关闭：方案 C 只在按下时跳一次，
        /// 松开再跳会变成两次叠加，节奏偏急。
        /// </summary>
        public bool playOnRelease = false;

        /// <summary>标签贴图的名字前缀（工程里所有标签贴图都叫 GameUI_XXX）。</summary>
        private const string LabelSpritePrefix = "GameUI_";

        /// <summary>标签贴图的名字后缀排除：勾选标记（GameUI_XXXMark）。</summary>
        private const string LabelSpriteSuffixMark = "Mark";

        /// <summary>标签贴图的名字后缀排除：表情装饰（GameUI_HappyFace）。</summary>
        private const string LabelSpriteSuffixFace = "Face";

        /// <summary>被跳动的节点（解析结果，Awake 一次性分配，避免每帧取组件）。</summary>
        private RectTransform[] _rects;

        /// <summary>各跳动节点的基准缩放：Awake 捕获，起跳与复位都以它为准。</summary>
        private Vector3[] _baseScales;

        /// <summary>当前生效的跳动目标数量。</summary>
        private int _targetCount;

        /// <summary>是否已完成初始化（Awake 成功解析出至少一个可跳节点后为真）。</summary>
        private bool _initialized;

        /// <summary>当前是否有一次跳正在进行。</summary>
        private bool _hopping;

        /// <summary>本次跳已经过去的秒数（unscaled），用来推出延迟段与起跳段。</summary>
        private float _elapsed;

        /// <summary>是否已订阅 <see cref="ButtonFeel.PhaseChanged"/>，保证退订不重复也不漏。</summary>
        private bool _subscribed;

        /// <summary>
        /// 初始化：解析按钮反馈主组件与跳动节点、捕获各节点的基准缩放。
        /// 这里不做任何逐帧分配，也不订阅任何点击回调。
        /// </summary>
        private void Awake()
        {
            if (feel == null) feel = GetComponentInParent<ButtonFeel>();

            ResolveTargets();
        }

        /// <summary>
        /// 启用时订阅 <see cref="ButtonFeel.PhaseChanged"/>。
        /// 阶段回调只在阶段真正切换时触发一次，因此这里订阅一次即可，不需要每帧轮询阶段。
        /// </summary>
        private void OnEnable()
        {
            if (feel == null) feel = GetComponentInParent<ButtonFeel>();
            if (feel == null) return;

            if (!_subscribed)
            {
                feel.PhaseChanged += OnFeelPhaseChanged;
                _subscribed = true;
            }
        }

        /// <summary>
        /// 停用时退订，并把所有被跳节点的缩放立刻复位到各自基准、停掉计时。
        /// 这样对象在放大到一半时被隐藏、或整个面板被关掉时，文字不会停在半路。
        /// </summary>
        private void OnDisable()
        {
            if (_subscribed && feel != null)
            {
                feel.PhaseChanged -= OnFeelPhaseChanged;
            }
            _subscribed = false;

            _hopping = false;
            _elapsed = 0f;
            WriteScale(1f);
        }

        /// <summary>
        /// 首帧前补一次冲突检查。
        /// <see cref="ButtonFeel"/> 的 Awake 未必早于本组件的 Awake，
        /// Awake 里那次剔除可能因为 feel.target 还没解析出来而落空，这里在 Start 里补一次。
        /// </summary>
        private void Start()
        {
            EnsureTargetsAreNotFeelTarget();
        }

        /// <summary>
        /// 每帧推进：累加 unscaled 步长，按延迟段 / 起跳段推进曲线并写入缩放。
        /// 跳的全程只写 localScale，不碰锚点位置与尺寸，也不写旋转。
        /// </summary>
        private void Update()
        {
            if (!_initialized || !_hopping) return;

            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f) return;

            _elapsed += dt;

            // 延迟段：还没到起跳时刻，什么都不写，文字保持基准缩放。
            if (_elapsed < ButtonFeelDefaults.TextHopDelay) return;

            float duration = ButtonFeelDefaults.TextHopDuration;
            float t = duration > 0f ? (_elapsed - ButtonFeelDefaults.TextHopDelay) / duration : 1f;

            if (t >= 1f)
            {
                // 收尾这一帧直接写基准值，保证落位精确等于基准（不留在 0.9999 上）。
                WriteScale(1f);
                _hopping = false;
                return;
            }

            // 钟形曲线：t = 0.5 处为 1（峰值），两端为 0。
            float k = Mathf.LerpUnclamped(1f, ButtonFeelDefaults.TextHopPeak, ButtonFeelCurves.TextHop(t));
            WriteScale(k);
        }

        /// <summary>
        /// 阶段回调：按开关决定是否起跳。
        /// 按下时起跳（方案 C 的主路径）；松开时按 playOnRelease 决定是否再跳一次；
        /// 进入禁用态则立刻停跳并复位，避免文字停在放大的半路上。
        /// </summary>
        /// <param name="phase">刚刚切换到的阶段。</param>
        private void OnFeelPhaseChanged(ButtonFeel.ButtonFeelPhase phase)
        {
            if (!_initialized) return;

            if (phase == ButtonFeel.ButtonFeelPhase.Press)
            {
                if (playOnPress) StartHop();
                return;
            }

            if (phase == ButtonFeel.ButtonFeelPhase.Release)
            {
                if (playOnRelease) StartHop();
                return;
            }

            if (phase == ButtonFeel.ButtonFeelPhase.Disabled)
            {
                StopHop();
            }
        }

        /// <summary>
        /// 起跳：清空计时重新开始，并把所有被跳节点的缩放立刻拉回各自基准。
        /// 重新开始时回到基准而不是接着当前值往上叠，这样连续按下不会出现越叠越大的放大。
        /// </summary>
        private void StartHop()
        {
            _elapsed = 0f;
            _hopping = true;
            WriteScale(1f);
        }

        /// <summary>停跳：计时归零、缩放复位到各自基准。</summary>
        private void StopHop()
        {
            _hopping = false;
            _elapsed = 0f;
            WriteScale(1f);
        }

        /// <summary>
        /// 写入缩放：每个目标的 X / Y 乘同一个系数 k，Z 保持各自的基准值。
        /// 系数为 1 时直接写回基准本身，因此收尾能精确回到基准。
        /// </summary>
        /// <param name="k">缩放系数（1 = 基准，峰值见 <see cref="ButtonFeelDefaults.TextHopPeak"/>）。</param>
        private void WriteScale(float k)
        {
            if (_rects == null) return;

            for (int i = 0; i < _targetCount; i++)
            {
                RectTransform rect = _rects[i];
                if (rect == null) continue;

                Vector3 baseScale = _baseScales[i];
                Vector3 scale;
                if (k == 1f)
                {
                    // 系数为 1 时原样写回基准，保证收尾帧精确等于基准（不留在 0.9999 上）。
                    scale = baseScale;
                }
                else
                {
                    scale.x = baseScale.x * k;
                    scale.y = baseScale.y * k;
                    scale.z = baseScale.z;
                }

                rect.localScale = scale;
            }
        }

        /// <summary>
        /// 解析要跳动的节点。
        /// 顺序：
        /// a) 人工显式指定 <see cref="textTarget"/> → 只用这一个；
        /// b) 子树里有 TMP_Text / UnityEngine.UI.Text → 用它（保持 T-0103 的旧行为）；
        /// c) 否则（<see cref="includeLabelSprites"/> 开启时）→ 用全部标签贴图节点；
        /// d) 都没有 → 不初始化，组件空转。
        /// 任何一种情况下都不允许把 <see cref="ButtonFeel"/> 的缩放目标（按钮自身）当成跳动目标。
        /// </summary>
        private void ResolveTargets()
        {
            RectTransform feelTarget = feel != null ? feel.target : null;

            // a) 人工显式指定：只跳这一个节点。
            if (textTarget != null)
            {
                if (textTarget == feelTarget) return; // 与手感主组件撞车 → 剔除，组件空转。
                _rects = new RectTransform[1];
                _baseScales = new Vector3[1];
                _rects[0] = textTarget;
                _baseScales[0] = textTarget.localScale;
                _targetCount = 1;
                _initialized = true;
                return;
            }

            // b) 子树里有真文字组件：跳它（标签将来换成文本时走这条）。
            RectTransform textNode = FindTextNode(transform, feelTarget);
            if (textNode != null)
            {
                _rects = new RectTransform[1];
                _baseScales = new Vector3[1];
                _rects[0] = textNode;
                _baseScales[0] = textNode.localScale;
                _targetCount = 1;
                _initialized = true;
                return;
            }

            // c) 没有真文字：跳标签贴图节点（本工程 22 个按钮走的都是这一条）。
            if (!includeLabelSprites) return;

            int count = CountLabelSprites(feelTarget);
            if (count <= 0) return;

            _rects = new RectTransform[count];
            _baseScales = new Vector3[count];

            int index = 0;
            int childCount = transform.childCount;
            for (int i = 0; i < childCount; i++)
            {
                RectTransform child = transform.GetChild(i) as RectTransform;
                if (child == null) continue;
                if (!IsLabelSprite(child)) continue;
                if (child == feelTarget) continue; // 与手感主组件撞车 → 剔除。
                _rects[index] = child;
                _baseScales[index] = child.localScale;
                index++;
            }

            _targetCount = index;
            _initialized = index > 0;
        }

        /// <summary>
        /// 冲突保护：跳动目标不能与 <see cref="ButtonFeel"/> 的缩放目标是同一个 RectTransform，
        /// 否则两个组件会互相覆盖同一条 localScale（文字跳把按钮的缩放盖掉）。
        /// <para>
        /// <see cref="ButtonFeel"/> 的 Awake 未必早于本组件的 Awake，Awake 里那次剔除可能因为
        /// feel.target 还没解析出来而落空，这里在 Start 里补一次。
        /// </para>
        /// </summary>
        private void EnsureTargetsAreNotFeelTarget()
        {
            if (!_initialized) return;
            if (_rects == null) return;
            if (feel == null || feel.target == null) return;

            RectTransform feelTarget = feel.target;

            int write = 0;
            for (int i = 0; i < _targetCount; i++)
            {
                RectTransform rect = _rects[i];
                if (rect == null) continue;
                if (rect == feelTarget) continue; // 撞车 → 剔除。

                _rects[write] = rect;
                _baseScales[write] = _baseScales[i];
                write++;
            }

            for (int i = write; i < _targetCount; i++)
            {
                _rects[i] = null;
                _baseScales[i] = Vector3.zero;
            }

            _targetCount = write;
            _initialized = write > 0;
        }

        /// <summary>
        /// 在子树（含自身）里找第一个带文字组件的节点，跳过与手感主组件冲突的那个。
        /// 优先 TMP_Text（工程用的是 TextMeshPro 3.0.7），再退回到旧版 UnityEngine.UI.Text。
        /// </summary>
        /// <param name="root">要往下找的根节点。</param>
        /// <param name="excluded">要跳过的节点（通常是手感主组件的缩放目标）。</param>
        /// <returns>找到的 RectTransform；没找到时返回 null。</returns>
        private static RectTransform FindTextNode(Transform root, RectTransform excluded)
        {
            RectTransform self = root as RectTransform;
            if (self != null && self != excluded && HasTextComponent(root)) return self;

            int childCount = root.childCount;
            for (int i = 0; i < childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child == null) continue;

                RectTransform found = FindTextNode(child, excluded);
                if (found != null) return found;
            }

            return null;
        }

        /// <summary>
        /// 判断某个节点上是否带文字组件：先看 TextMeshPro（工程用的是 TMP 3.0.7），再看旧版 UGUI Text。
        /// </summary>
        /// <param name="node">待检查的节点。</param>
        /// <returns>带文字组件时返回 true。</returns>
        private static bool HasTextComponent(Transform node)
        {
            GameObject go = node.gameObject;
            if (go.GetComponent<TMPro.TMP_Text>() != null) return true;
            if (go.GetComponent<UnityEngine.UI.Text>() != null) return true;
            return false;
        }

        /// <summary>
        /// 数一数有多少个可跳的标签贴图节点（用于在 Awake 里一次性分配数组）。
        /// </summary>
        /// <param name="excluded">要跳过的节点（通常是手感主组件的缩放目标）。</param>
        /// <returns>可跳的标签贴图节点数量。</returns>
        private int CountLabelSprites(RectTransform excluded)
        {
            int count = 0;

            int childCount = transform.childCount;
            for (int i = 0; i < childCount; i++)
            {
                RectTransform child = transform.GetChild(i) as RectTransform;
                if (child == null) continue;
                if (!IsLabelSprite(child)) continue;
                if (child == excluded) continue;
                count++;
            }

            return count;
        }

        /// <summary>
        /// 判断一个节点是不是本工程的「标签贴图」：
        /// 名字以 GameUI_ 开头、且不以 Mark / Face 结尾、并且带 Graphic 组件。
        /// <para>
        /// GameUI_XXXMark 是勾选标记、GameUI_HappyFace 是表情装饰，都不是标签；
        /// ChallengeScoreboard-* 是挑战计分板，不以 GameUI_ 开头，也不是标签。
        /// </para>
        /// </summary>
        /// <param name="node">待判断的节点（一般是按钮的直接子节点）。</param>
        /// <returns>是标签贴图节点时返回 true。</returns>
        public static bool IsLabelSprite(RectTransform node)
        {
            if (node == null) return false;

            string nodeName = node.name;
            if (string.IsNullOrEmpty(nodeName)) return false;
            if (!nodeName.StartsWith(LabelSpritePrefix, System.StringComparison.Ordinal)) return false;
            if (nodeName.EndsWith(LabelSpriteSuffixMark, System.StringComparison.Ordinal)) return false;
            if (nodeName.EndsWith(LabelSpriteSuffixFace, System.StringComparison.Ordinal)) return false;

            return node.GetComponent<Graphic>() != null;
        }
    }
}
