using UnityEngine;
using UnityEngine.UI;

namespace RunningGame.UI
{
    /// <summary>
    /// 关卡开场提示弹窗控制器：在 GameScene1 / GameScene2 打开时显示，
    /// 使用 ControlCardboard 作为面板底图，介绍玩法；点击 Resume 后进入游戏。
    /// </summary>
    public class IntroPopupController : MonoBehaviour
    {
        [Header("弹窗")]
        public GameObject panelRoot;
        public Button resumeButton;

        [Header("设置")]
        public bool pauseGameWhileOpen = true;
        public bool hidePauseEscapeWhileOpen = true;

        /// <summary>弹窗关闭（玩家点击 Resume 正式进入游戏）时触发，供镜头开场序列等外部系统监听。</summary>
        public event System.Action Closed;

        /// <summary>弹窗当前是否处于打开（冻结）状态。</summary>
        public bool IsOpen => _isOpen;

        /// <summary>
        /// 因按下"空格"而关闭弹窗时记录的帧号。角色会忽略这一帧的空格，
        /// 避免"用空格开始游戏"导致角色开局自动跳一次。
        /// </summary>
        public static int SpaceResumeFrame { get; private set; } = int.MinValue;

        private float _savedTimeScale = 1f;
        private bool _isOpen;
        private bool _closing;
        private PauseMenuController _pauseController;

        /// <summary>
        /// 本次恢复是不是由"空格"触发：按下空格的那一帧置位，
        /// 由按钮监听器在受理请求时取走，真正恢复游戏的那一刻才用来记 SpaceResumeFrame。
        /// </summary>
        private bool _resumeTriggeredBySpace;

        /// <summary>弹窗卡片（Panel_Intro）：Canvas 之下真正可见的那一块面板。</summary>
        private Transform _card;

        /// <summary>卡片上的开合过渡组件，运行时补挂。</summary>
        private ButtonFeelPanel _cardFeel;

        private void Awake()
        {
            _pauseController = FindObjectOfType<PauseMenuController>();
            if (resumeButton != null)
                resumeButton.onClick.AddListener(OnResumeButtonClicked);
            ResolvePanelFeel();
        }

        /// <summary>
        /// Resume 按钮的点击入口：把「关弹窗」这个离场动作交给门禁，等回弹播完再关。
        /// <para>
        /// <see cref="Close"/> 本身保持"直接调用即立即执行"，延时只加在这里的接线处。
        /// </para>
        /// </summary>
        private void OnResumeButtonClicked()
        {
            // 记录这次是不是"空格"触发：真正恢复游戏的那一刻才用它来记 SpaceResumeFrame。
            bool bySpace = _resumeTriggeredBySpace;
            _resumeTriggeredBySpace = false;

            ButtonExitGate.Run(this, () => OnResumeGated(bySpace));
        }

        /// <summary>
        /// 门禁到点后真正执行的关弹窗动作。
        /// </summary>
        /// <param name="bySpace">这次恢复是不是由空格键触发的。</param>
        private void OnResumeGated(bool bySpace)
        {
            // 空格触发时，在"真正恢复游戏"的那一刻才记录帧号：
            // 角色会忽略这一帧的空格，避免"用空格开始游戏"导致角色开局自动跳一次。
            // 若在按下空格的那一帧就记，记下的是仍被冻结的那一帧，
            // 真正恢复游戏的那一帧反而没被保护，机制就失效了。
            if (bySpace) SpaceResumeFrame = Time.frameCount;

            Close();
        }

        /// <summary>
        /// 找到弹窗 Canvas 下的 Panel_Intro 卡片，运行时给它补挂开合过渡组件（不改场景 / prefab）。
        /// <para>
        /// 过渡挂在卡片而不是 Canvas 上：Canvas 是根画布，它的 RectTransform 缩放由 Unity 接管，
        /// 改它没有任何效果；卡片才是弹窗真正显示的那一块。
        /// </para>
        /// </summary>
        private void ResolvePanelFeel()
        {
            if (panelRoot == null) return;

            Transform card = panelRoot.transform.Find("Panel_Intro");
            if (card == null) return;

            _card = card;
            _cardFeel = card.GetComponent<ButtonFeelPanel>();
            if (_cardFeel == null) _cardFeel = card.gameObject.AddComponent<ButtonFeelPanel>();
        }

        private void Start()
        {
            if (panelRoot != null)
                panelRoot.SetActive(true);
            Show();
        }

        private void Show()
        {
            _savedTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            if (pauseGameWhileOpen)
                Time.timeScale = 0f;

            _isOpen = true;
            _closing = false;

            // 卡片在上一轮关闭动画结束时被关掉了，这里先把它重新激活，
            // 这样 Canvas 一显示、卡片 OnEnable 就会自动播弹出。
            if (_card != null && !_card.gameObject.activeSelf)
                _card.gameObject.SetActive(true);

            if (panelRoot != null)
                panelRoot.SetActive(true);

            if (hidePauseEscapeWhileOpen && _pauseController != null)
                _pauseController.allowEscape = false;

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        public void Close()
        {
            if (!_isOpen || _closing) return;
            _isOpen = false;
            _closing = true;

            // 恢复时间与输入：与改造前完全一致（立即恢复），不因为多了一段关闭动画就改时机。
            if (pauseGameWhileOpen)
                Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;

            if (hidePauseEscapeWhileOpen && _pauseController != null)
                _pauseController.allowEscape = true;

            // 不改动光标：与暂停菜单一致，保持可见/解锁状态。

            // 关闭走 Q 弹过渡：卡片缩到 0.94 之后由过渡组件关掉卡片，
            // 再由回调关掉整块 Canvas 并通知外部系统。
            if (_cardFeel != null && _cardFeel.isActiveAndEnabled)
            {
                _cardFeel.PlayClose(OnPanelClosed);
                return;
            }

            OnPanelClosed();
        }

        /// <summary>
        /// 关闭动画播完：关掉整块 Canvas，并通知外部系统（如开场镜头序列）游戏已正式进入。
        /// </summary>
        private void OnPanelClosed()
        {
            _closing = false;

            if (panelRoot != null)
                panelRoot.SetActive(false);

            // 通知外部系统（如开场镜头序列）游戏已正式进入
            Closed?.Invoke();
        }

        private void Update()
        {
            // 弹窗打开时，按回车 / 小键盘回车 / 空格 都等同于点击 Resume。
            if (!_isOpen) return;

            bool enter = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
            bool space = Input.GetKeyDown(KeyCode.Space);
            if (!enter && !space) return;

            if (resumeButton != null)
            {
                // 标记这次是不是空格触发：真正恢复游戏的那一刻才记录 SpaceResumeFrame。
                _resumeTriggeredBySpace = space;

                // 回车 / 空格等价于"点击 Resume"：直接触发按钮的 onClick，
                // 点击音由按钮上的 UiButtonSfx 统一发出（这里不再手动播，避免与 onClick 双响）。
                // 门禁挂在按钮的监听器上，所以这条路径自动被延时覆盖；
                // 等待期间再按回车 / 空格，动作会被门禁的 pending 挡住（被忽略）。
                resumeButton.onClick.Invoke();
                return;
            }

            // 没有按钮就没有回弹可等：兜底路径保持即时（不加延时）。
            // 但离场门禁等待期间同样忽略，避免交错状态。
            if (ButtonExitGate.IsPending) return;

            // 记录这一帧是"空格"关闭的，让角色忽略这次空格，避免开局自动跳。
            if (space) SpaceResumeFrame = Time.frameCount;

            Close();
        }

        private void OnDisable()
        {
            _closing = false;
            if (_isOpen && pauseGameWhileOpen)
            {
                _isOpen = false;
                Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;
                if (hidePauseEscapeWhileOpen && _pauseController != null)
                    _pauseController.allowEscape = true;
            }
        }
    }
}
