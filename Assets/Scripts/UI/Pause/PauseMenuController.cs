using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;

namespace RunningGame.UI
{
    /// <summary>
    /// 暂停菜单控制器：在 GameScene1 / GameScene2 中按 ESC 打开/关闭暂停界面。
    /// 所有交互与动画均使用 unscaled 时间，避免受 timeScale 影响。
    /// </summary>
    public class PauseMenuController : MonoBehaviour
    {
        [Header("暂停界面")]
        public GameObject menuRoot;
        public GameObject settingsPanel;
        public Button resumeButton;
        public Button optionsButton;
        public Button mainMenuButton;
        public Button settingsBackButton;

        [Header("焦点指示（可留空）")]
        public RectTransform pointer;
        public RectTransform[] menuButtonRects;

        [Header("设置")]
        public string mainMenuScene = "StartScene";
        public bool allowEscape = true;

        private float _savedTimeScale = 1f;
        private Vector2 _pointerHomePosition;
        private float _referenceButtonY;
        private bool _isPaused;

        /// <summary>暂停面板（Panel_Pause）的开合过渡组件，运行时补挂。</summary>
        private ButtonFeelPanel _menuFeel;

        /// <summary>设置面板（Panel_Options）的开合过渡组件，运行时补挂。</summary>
        private ButtonFeelPanel _settingsFeel;

        /// <summary>本组弹窗共享的压暗层（Scrim），运行时补挂。</summary>
        private ModalScrimGroup _scrimGroup;

        private void Awake()
        {
            if (pointer != null)
                _pointerHomePosition = pointer.anchoredPosition;

            var reference = resumeButton != null
                ? (RectTransform)resumeButton.transform
                : (menuButtonRects != null && menuButtonRects.Length > 0 ? menuButtonRects[0] : null);
            if (reference != null)
            {
                _referenceButtonY = reference.anchoredPosition.y;
            }

            if (settingsBackButton == null && settingsPanel != null)
            {
                foreach (var b in settingsPanel.GetComponentsInChildren<Button>(true))
                    if (b.name == "Button_Back") settingsBackButton = b;
            }

            // 离场门禁：这四个按钮点了之后按钮自己都会离开画面
            // （关掉所在面板 / 换场景），所以等回弹播完再执行动作。
            // 下面的 public 方法本身保持"直接调用即立即执行"——Update 的 Esc 是直接调方法的，
            // Esc 不加延时（用户明确要求）。
            if (resumeButton != null) resumeButton.onClick.AddListener(() => ButtonExitGate.Run(this, OnResume));
            if (optionsButton != null) optionsButton.onClick.AddListener(() => ButtonExitGate.Run(this, OnOptions));
            if (mainMenuButton != null)
            {
                mainMenuButton.onClick.RemoveAllListeners();
                mainMenuButton.onClick.AddListener(() => ButtonExitGate.Run(this, OnMainMenu));
            }
            if (settingsBackButton != null) settingsBackButton.onClick.AddListener(() => ButtonExitGate.Run(this, OnSettingsBack));

            if (menuRoot != null) menuRoot.SetActive(false);
            if (settingsPanel != null) settingsPanel.SetActive(false);

            // 运行时给两个面板补挂开合过渡组件（不改场景、不改 prefab）。
            // 补挂时两个面板都处于隐藏状态，组件的 Awake 会被推迟到真正显示的那一刻，
            // 因此不会在场景启动时误播一次弹出动画。
            _menuFeel = EnsurePanelFeel(menuRoot);
            _settingsFeel = EnsurePanelFeel(settingsPanel);

            // 运行时给本组弹窗挂上**共享的压暗层**。
            // 压暗层建在 PauseCanvas 下（Panel_Pause / Panel_Options 的外面），
            // 不在被缩放的物体内部 —— 面板做 Q 弹缩放时灰底纹丝不动，永远全屏铺满。
            // 这正是原来「按 Esc 关闭暂停时四周露出一圈原色」的根因修复。
            // 同时禁用 Panel_Pause 内部那块老灰底，避免新旧两层 0.55 叠成近黑。
            _scrimGroup = ModalScrimGroup.Attach(
                menuRoot != null ? menuRoot.transform.parent as RectTransform : null,
                true,
                menuRoot,
                settingsPanel);
        }

        /// <summary>
        /// 运行时给面板补挂开合过渡组件：已经有就取，没有就挂一个。
        /// 面板一律走运行时补挂，不改场景与 prefab。
        /// </summary>
        /// <param name="panel">目标面板 GameObject，可以为空。</param>
        /// <returns>面板上的过渡组件；面板为空时返回 null。</returns>
        private static ButtonFeelPanel EnsurePanelFeel(GameObject panel)
        {
            if (panel == null) return null;
            ButtonFeelPanel feel = panel.GetComponent<ButtonFeelPanel>();
            if (feel == null) feel = panel.AddComponent<ButtonFeelPanel>();
            return feel;
        }

        /// <summary>
        /// 显示面板：还没显示时激活它，激活后的 OnEnable 会自动播弹出；
        /// 面板正处在关闭动画里（此时仍是激活状态）则直接重播弹出，把它拉回来。
        /// </summary>
        /// <param name="panel">要显示的面板。</param>
        /// <param name="feel">该面板上的过渡组件，可以为空。</param>
        private static void ShowPanel(GameObject panel, ButtonFeelPanel feel)
        {
            if (panel == null) return;
            if (!panel.activeSelf)
            {
                panel.SetActive(true);
                return;
            }
            if (feel != null) feel.PlayOpen();
        }

        /// <summary>
        /// 关闭面板：走 Q 弹关闭过渡，缩到 0.94 之后由过渡组件自动 SetActive(false)。
        /// 面板本来就没显示时不做任何事。
        /// </summary>
        /// <param name="panel">要关闭的面板。</param>
        /// <param name="feel">该面板上的过渡组件，可以为空。</param>
        private static void ClosePanel(GameObject panel, ButtonFeelPanel feel)
        {
            if (panel == null) return;
            if (feel != null)
            {
                feel.PlayClose();
                return;
            }
            panel.SetActive(false);
        }

        private void Update()
        {
            if (allowEscape && Input.GetKeyDown(KeyCode.Escape))
            {
                // 离场门禁等待期间忽略 Esc：否则会出现"正在等场景切换，暂停面板却被关掉"的交错状态。
                // 没有 pending 时 Esc 保持即时（Esc 不是按钮路径，不加延时）。
                if (!ButtonExitGate.IsPending)
                {
                    if (settingsPanel != null && settingsPanel.activeSelf)
                    {
                        OnSettingsBack();
                    }
                    else
                    {
                        if (_isPaused) OnResume();
                        else OpenPause();
                    }
                }
            }

            UpdatePointerPosition();
        }

        private void OpenPause()
        {
            _savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            _isPaused = true;

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;

            ShowPanel(menuRoot, _menuFeel);
            HideSettings();
            Select(resumeButton);
            UpdatePointerPosition();
        }

        public void OnResume()
        {
            ClosePanel(menuRoot, _menuFeel);
            HideSettings();
            _isPaused = false;
            Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;
        }

        public void OnOptions()
        {
            if (settingsPanel == null) return;
            ClosePanel(menuRoot, _menuFeel);
            ShowPanel(settingsPanel, _settingsFeel);
        }

        public void OnSettingsBack()
        {
            ClosePanel(settingsPanel, _settingsFeel);
            ShowPanel(menuRoot, _menuFeel);
            Select(resumeButton);
        }

        public void OnMainMenu()
        {
            _isPaused = false;
            Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;
            if (string.IsNullOrEmpty(mainMenuScene)) return;
            if (!Application.CanStreamedLevelBeLoaded(mainMenuScene))
            {
                Debug.LogWarning($"[Pause] 场景 \"{mainMenuScene}\" 未加入 Build Settings，无法加载。");
                return;
            }
            SceneManager.LoadScene(mainMenuScene);
        }

        private void HideSettings()
        {
            ClosePanel(settingsPanel, _settingsFeel);
        }

        private void Select(Button target)
        {
            if (target == null || EventSystem.current == null) return;
            EventSystem.current.SetSelectedGameObject(null);
            EventSystem.current.SetSelectedGameObject(target.gameObject);
        }

        private void UpdatePointerPosition()
        {
            var es = EventSystem.current;
            if (es == null) return;
            var selected = es.currentSelectedGameObject;

            if (pointer == null || menuButtonRects == null || menuButtonRects.Length == 0) return;
            if (!menuRoot || !menuRoot.activeSelf) return;
            if (selected == null) return;

            for (int i = 0; i < menuButtonRects.Length; i++)
            {
                var rt = menuButtonRects[i];
                if (rt != null && rt.gameObject == selected)
                {
                    pointer.anchoredPosition = new Vector2(
                        _pointerHomePosition.x,
                        _pointerHomePosition.y + (rt.anchoredPosition.y - _referenceButtonY));
                    if (!pointer.gameObject.activeSelf) pointer.gameObject.SetActive(true);
                    return;
                }
            }
        }

        private void OnDisable()
        {
            if (_isPaused)
            {
                _isPaused = false;
                Time.timeScale = _savedTimeScale > 0f ? _savedTimeScale : 1f;
            }
        }
    }
}
