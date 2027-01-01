using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;

namespace RunningGame.UI
{
    /// <summary>
    /// 运行时自动给场景里所有按钮补齐音效组件与新手感体系，无需手动逐个挂载。
    /// <para>
    /// 补齐的东西分两套：
    /// 音效侧是 <see cref="UiButtonSfx"/>（悬停音 / 点击音，pitch 随机由 <see cref="UiSfxPitchPool"/> 负责）；
    /// 手感侧是 <see cref="ButtonFeel"/>（主状态机：待机呼吸 / 悬停放大歪头 / 按下压扁 / 松开回弹）、
    /// <see cref="ButtonFeelTextHop"/>（文字二次跳）与 <see cref="ButtonFeelParticles"/>（粒子接口骨架，默认关闭）。
    /// </para>
    /// <para>
    /// 会覆盖未激活面板（暂停、结算、设置等）里的按钮，以及运行时动态生成的按钮（关卡列表 3/4/5）。
    /// 因此扫描必须带 includeInactive：工程里 22 个按钮中有 18 个挂在默认隐藏的面板下
    /// （Panel_Pause / Panel_Options / Panel_Intro / ResultPanel / Panel_LevelSelect），
    /// 少了这个参数就只能拿到主菜单那 4 个。
    /// </para>
    /// <para>
    /// 与旧手感的关系：<see cref="ButtonJuice"/> 同样写按钮自身的 localScale，
    /// 和 <see cref="ButtonFeel"/> 必须二选一、不能同时跑。
    /// 这里在运行时把 <see cref="ButtonJuice"/> 停用（只改 enabled，不销毁、不动它的序列化字段），
    /// 旧组件与外部对它的引用都留着，随时可以回退。
    /// </para>
    /// <para>
    /// 幂等：每个组件都是「已存在则跳过」，重复扫描不会重复挂载、不会重复停用、不会重复订阅。
    /// 绑定路径不做逐帧分配，不使用 LINQ，不拼字符串，不写日志。
    /// </para>
    /// </summary>
    public class UiSfxAutoBinder : MonoBehaviour
    {
        private static UiSfxAutoBinder _runner;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Bootstrap()
        {
            if (_runner != null) return;
            var go = new GameObject("UiSfxAutoBinder");
            DontDestroyOnLoad(go);
            _runner = go.AddComponent<UiSfxAutoBinder>();
        }

        private void Awake()
        {
            if (_runner != null && _runner != this)
            {
                Destroy(gameObject);
                return;
            }
            _runner = this;
            SceneManager.sceneLoaded += OnSceneLoaded;
            StartCoroutine(BindRoutine());
        }

        private void OnDestroy()
        {
            if (_runner == this) SceneManager.sceneLoaded -= OnSceneLoaded;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            StartCoroutine(BindRoutine());
        }

        // 小键盘 8/2（NumLock 开启时）也能上下移动焦点；方向键/W/S 由 Vertical 轴处理。
        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Keypad8)) MoveSelection(up: true);
            else if (Input.GetKeyDown(KeyCode.Keypad2)) MoveSelection(up: false);
        }

        private static void MoveSelection(bool up)
        {
            var es = EventSystem.current;
            if (es == null) return;
            var current = es.currentSelectedGameObject;
            if (current == null) return;

            var selectable = current.GetComponent<Selectable>();
            if (selectable == null) return;

            var next = up ? selectable.FindSelectableOnUp() : selectable.FindSelectableOnDown();
            if (next != null && next != selectable)
                es.SetSelectedGameObject(next.gameObject);
        }

        // 场景加载后分几帧反复扫描，确保运行时生成的按钮也能被覆盖。
        // TitleScreenController 在 Awake 里克隆出来的关卡按钮 3/4/5 也落在这几轮之内：
        // 克隆发生在场景 Awake 阶段，而本协程在 AfterSceneLoad 就开始跑，第一次扫描已经能扫到它们。
        private IEnumerator BindRoutine()
        {
            BindAll();
            for (int i = 0; i < 5; i++)
            {
                yield return null;
                BindAll();
            }
            yield return new WaitForSecondsRealtime(0.5f);
            BindAll();
            yield return new WaitForSecondsRealtime(1.0f);
            BindAll();
            yield return new WaitForSecondsRealtime(2.0f);
            BindAll();
        }

        private static void BindAll()
        {
            var buttons = FindObjectsOfType<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                var button = buttons[i];
                if (button == null) continue;

                var go = button.gameObject;

                if (go.GetComponent<UiButtonSfx>() == null)
                    go.AddComponent<UiButtonSfx>();

                BindFeel(go);
            }
        }

        /// <summary>
        /// 给单个按钮补齐新手感体系，并把同节点上的旧手感 <see cref="ButtonJuice"/> 停用。
        /// <para>
        /// 顺序很重要：先停旧组件、再挂新组件。
        /// <see cref="ButtonJuice"/> 停用时会把 localScale 复位成它自己捕获的基准，
        /// 先让它复位完，新 <see cref="ButtonFeel"/> 捕获到的基准才是干净的那个值。
        /// </para>
        /// <para>
        /// 幂等：三个新组件都是「已存在则跳过」；ButtonJuice 只在它还开着时才去关它，
        /// 所以重复扫描既不会重复挂，也不会重复触发它的 OnDisable 复位。
        /// </para>
        /// </summary>
        /// <param name="go">按钮所在的 GameObject。</param>
        private static void BindFeel(GameObject go)
        {
            // 1) 旧手感下线：ButtonJuice 与 ButtonFeel 都写按钮自身的 localScale，只能留一个。
            //    只改 enabled，不 Destroy，避免打断外部对它的引用，也不改它的序列化字段。
            var juice = go.GetComponent<ButtonJuice>();
            if (juice != null && juice.enabled) juice.enabled = false;

            // 2) 手感主组件：写按钮自身的 localScale 与 localEulerAngles.z。
            //    目标显式指向按钮自己的 RectTransform，绝不碰 anchoredPosition / sizeDelta。
            var feel = go.GetComponent<ButtonFeel>();
            if (feel == null) feel = go.AddComponent<ButtonFeel>();

            var rect = go.GetComponent<RectTransform>();
            if (feel.target == null && rect != null) feel.target = rect;

            // 3) 文字二次跳：只在按钮确实有可跳的目标时才挂。
            //    本工程的按钮标签是 sprite 贴图而不是文本组件，所以「可跳的目标」有两类：
            //    一是「与按钮自身分离的文字节点」（标签将来换成 TMP_Text / UGUI Text 的情形），
            //    二是「标签贴图节点」（直接子节点里名字以 GameUI_ 开头、不以 Mark / Face 结尾、
            //    带 Graphic 组件的那个节点；一个按钮可能有两张，例如「LEVEL」+「1」）。
            //    两个条件都不满足就不挂：没有目标的组件挂上去也只是空转。
            //    ButtonFeelTextHop 内部还有冲突保护：跳动目标绝不会与 ButtonFeel 的缩放目标
            //    （按钮自身）是同一个 RectTransform，不会两个组件抢同一条 localScale。
            if (go.GetComponent<ButtonFeelTextHop>() == null && HasHoppableTextTarget(go))
            {
                var hop = go.AddComponent<ButtonFeelTextHop>();
                hop.feel = feel;
                // textTarget 刻意不在这里赋值，交给组件自己在 Awake 里解析：
                // 它会先找子树里的文字组件节点，找不到就退回全部标签贴图节点（可能不止一张）。
                // 注意：AddComponent 之后不要再写 textTarget = null——
                // 对已激活的按钮，组件的 Awake 已经解析过一次，那一句会把解析结果抹掉，
                // 让 textTarget 与组件内部真正写入的节点对不上。
                // 对未激活的按钮（隐藏面板里），Awake 还没跑，textTarget 本来就是 null。
            }

            // 4) 粒子骨架：接口与开关，E′ 决议默认关闭，这里保持默认 false 不动。
            if (go.GetComponent<ButtonFeelParticles>() == null)
            {
                var particles = go.AddComponent<ButtonFeelParticles>();
                particles.feel = feel;
                particles.particlesEnabled = false;
            }
        }

        /// <summary>
        /// 判断按钮上是否存在可跳的目标：
        /// 要么有「与按钮自身分离」的文字节点，要么有「标签贴图节点」。
        /// <para>
        /// 本工程的标签是 sprite 贴图而不是文本组件，只看文字节点会让 22 个按钮一个都挂不上
        /// （实测 <see cref="HasDetachedTextNode"/> 对 22/22 都返回 false），
        /// 因此这里把标签贴图也计入可跳目标。
        /// </para>
        /// </summary>
        /// <param name="go">按钮所在的 GameObject。</param>
        /// <returns>存在可跳目标时返回 true。</returns>
        private static bool HasHoppableTextTarget(GameObject go)
        {
            if (HasDetachedTextNode(go)) return true;
            return HasLabelSpriteChild(go);
        }

        /// <summary>
        /// 判断按钮有没有标签贴图节点：
        /// 直接子节点里存在名字以 GameUI_ 开头、且不以 Mark / Face 结尾、带 Graphic 组件的节点。
        /// <para>
        /// 判定规则与 <see cref="ButtonFeelTextHop.IsLabelSprite"/> 完全一致，
        /// 这里复用它，避免两处规则各改各的。
        /// </para>
        /// </summary>
        /// <param name="go">按钮所在的 GameObject。</param>
        /// <returns>存在标签贴图节点时返回 true。</returns>
        private static bool HasLabelSpriteChild(GameObject go)
        {
            Transform parent = go.transform;

            int childCount = parent.childCount;
            for (int i = 0; i < childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child == null) continue;

                RectTransform rect = child as RectTransform;
                if (rect == null) continue;

                if (ButtonFeelTextHop.IsLabelSprite(rect)) return true;
            }

            return false;
        }

        /// <summary>
        /// 判断按钮上是否存在「与按钮自身分离」的文字节点：
        /// 按钮自身不带文字组件，并且子孙里至少有一个带文字组件的节点。
        /// <para>
        /// 按钮自身带文字时不能挂：文字节点就是按钮自身，
        /// 与 <see cref="ButtonFeel"/> 的缩放目标必然是同一个 RectTransform，无法分离。
        /// </para>
        /// <para>
        /// 全程用 GetComponent 与 transform 遍历，不产生任何托管分配。
        /// </para>
        /// </summary>
        /// <param name="go">按钮所在的 GameObject。</param>
        /// <returns>存在可分离的文字节点时返回 true。</returns>
        private static bool HasDetachedTextNode(GameObject go)
        {
            if (HasTextComponent(go)) return false;
            return HasTextInChildren(go.transform);
        }

        /// <summary>
        /// 判断某个节点上是否带文字组件：先看 TextMeshPro（工程用的是 TMP 3.0.7），再看旧版 UGUI Text。
        /// </summary>
        /// <param name="go">待检查的 GameObject。</param>
        /// <returns>带文字组件时返回 true。</returns>
        private static bool HasTextComponent(GameObject go)
        {
            if (go.GetComponent<TMPro.TMP_Text>() != null) return true;
            if (go.GetComponent<UnityEngine.UI.Text>() != null) return true;
            return false;
        }

        /// <summary>
        /// 递归查找子孙里第一个带文字组件的节点。
        /// 找不到文字组件的子节点时返回 false。
        /// </summary>
        /// <param name="parent">要往下找的父节点。</param>
        /// <returns>子孙里存在文字节点时返回 true。</returns>
        private static bool HasTextInChildren(Transform parent)
        {
            int childCount = parent.childCount;
            for (int i = 0; i < childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child == null) continue;
                if (HasTextComponent(child.gameObject)) return true;
                if (HasTextInChildren(child)) return true;
            }
            return false;
        }
    }
}
