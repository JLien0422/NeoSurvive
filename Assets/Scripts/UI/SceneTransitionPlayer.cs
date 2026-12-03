using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum SceneTransitionKind
{
    CrtOff,
    Glitch,
    Shatter
}

public sealed class SceneTransitionPlayer : MonoBehaviour
{
    private const string ResourcePath = "VFX/Transitions/SceneTransitionOverlay";
    private const string CrtOffState = "CrtOff";
    private const string GlitchState = "GlitchWipe";
    private const string ShatterState = "ShatterWipe";

    [SerializeField] private Image transitionImage;
    [SerializeField] private Animator transitionAnimator;
    [SerializeField, Min(0.1f)] private float crtOffDuration = 1.4f;
    [SerializeField, Range(0.1f, 0.9f)] private float crtOffLoadPoint = 0.58f;
    [SerializeField, Min(0.1f)] private float glitchDuration = 1.8f;
    [SerializeField, Range(0.1f, 0.9f)] private float glitchLoadPoint = 0.5f;
    [SerializeField, Min(0.1f)] private float shatterDuration = 2.8f;
    [SerializeField, Range(0.1f, 0.9f)] private float shatterLoadPoint = 0.58f;
    [SerializeField, Range(1, 5)] private int arrivalSettleFrames = 2;
    [SerializeField, Min(0f)] private float arrivalSettleDelay = 0.12f;

    private static SceneTransitionPlayer instance;
    private bool isTransitioning;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => instance = null;

    public static void LoadScene(
        string sceneName,
        SceneTransitionKind kind = SceneTransitionKind.Glitch,
        bool playCrtOnArrival = false)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
        {
            Debug.LogError("[SceneTransition] Scene name is empty.");
            return;
        }

        SceneTransitionPlayer player = GetOrCreate();
        if (player == null)
        {
            SceneManager.LoadScene(sceneName);
            return;
        }

        player.Begin(sceneName, kind, playCrtOnArrival);
    }

    public static void Play(SceneTransitionKind kind)
    {
        SceneTransitionPlayer player = GetOrCreate();
        if (player != null) player.BeginEffect(kind);
    }

    private static SceneTransitionPlayer GetOrCreate()
    {
        if (instance != null) return instance;

        SceneTransitionPlayer existing = FindObjectOfType<SceneTransitionPlayer>(true);
        if (existing != null) return existing;

        GameObject prefab = Resources.Load<GameObject>(ResourcePath);
        if (prefab == null)
        {
            Debug.LogError($"[SceneTransition] Prefab not found at Resources/{ResourcePath}.");
            return null;
        }

        return Instantiate(prefab).GetComponent<SceneTransitionPlayer>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
        transitionAnimator.updateMode = AnimatorUpdateMode.UnscaledTime;
        transitionImage.gameObject.SetActive(false);
    }

    private void Begin(string sceneName, SceneTransitionKind kind, bool playCrtOnArrival)
    {
        if (isTransitioning) return;
        StartCoroutine(PlayAndLoad(sceneName, kind, playCrtOnArrival));
    }

    private void BeginEffect(SceneTransitionKind kind)
    {
        if (isTransitioning) return;
        StartCoroutine(PlayEffect(kind));
    }

    private IEnumerator PlayEffect(SceneTransitionKind kind)
    {
        isTransitioning = true;
        transitionImage.gameObject.SetActive(true);
        transitionImage.raycastTarget = true;

        string stateName = kind == SceneTransitionKind.CrtOff ? CrtOffState :
            kind == SceneTransitionKind.Shatter ? ShatterState : GlitchState;
        float duration = kind == SceneTransitionKind.CrtOff ? crtOffDuration :
            kind == SceneTransitionKind.Shatter ? shatterDuration : glitchDuration;

        transitionAnimator.speed = 1f;
        transitionAnimator.Play(stateName, 0, 0f);
        yield return new WaitForSecondsRealtime(duration);
        Finish();
    }

    private IEnumerator PlayAndLoad(string sceneName, SceneTransitionKind kind, bool playCrtOnArrival)
    {
        isTransitioning = true;
        transitionImage.gameObject.SetActive(true);
        transitionImage.raycastTarget = true;

        string stateName = kind == SceneTransitionKind.CrtOff ? CrtOffState :
            kind == SceneTransitionKind.Shatter ? ShatterState : GlitchState;
        float duration = kind == SceneTransitionKind.CrtOff ? crtOffDuration :
            kind == SceneTransitionKind.Shatter ? shatterDuration : glitchDuration;
        float loadPoint = kind == SceneTransitionKind.CrtOff ? crtOffLoadPoint :
            kind == SceneTransitionKind.Shatter ? shatterLoadPoint : glitchLoadPoint;
        float closeDuration = duration * loadPoint;

        AsyncOperation loading = SceneManager.LoadSceneAsync(sceneName);
        if (loading == null)
        {
            Finish();
            yield break;
        }
        loading.allowSceneActivation = false;

        transitionAnimator.speed = 1f;
        transitionAnimator.Play(stateName, 0, 0f);
        yield return new WaitForSecondsRealtime(closeDuration);

        RectTransform imageRect = transitionImage.rectTransform;
        while (loading.progress < 0.9f)
        {
            float jitter = kind == SceneTransitionKind.Glitch ? 0.04f : 0.012f;
            float holdFrame = Mathf.Clamp01(loadPoint + Random.Range(-jitter, jitter));
            transitionAnimator.Play(stateName, 0, holdFrame);
            transitionAnimator.Update(0f);
            imageRect.anchoredPosition = kind == SceneTransitionKind.Glitch
                ? Random.insideUnitCircle * 2f
                : Vector2.zero;
            yield return new WaitForSecondsRealtime(0.05f);
        }

        imageRect.anchoredPosition = Vector2.zero;
        loading.allowSceneActivation = true;
        while (!loading.isDone)
            yield return null;

        if (playCrtOnArrival)
        {
            // 맵 Awake/Start 초기화가 끝날 때까지 가려서 첫 화면의 끊김을 노출하지 않는다.
            transitionAnimator.Play(stateName, 0, loadPoint);
            transitionAnimator.speed = 0f;
            for (int i = 0; i < arrivalSettleFrames; i++)
                yield return new WaitForEndOfFrame();
            if (arrivalSettleDelay > 0f)
                yield return new WaitForSecondsRealtime(arrivalSettleDelay);

            transitionAnimator.Play(CrtOffState, 0, 1f);
            transitionAnimator.speed = -1f;
            yield return new WaitForSecondsRealtime(crtOffDuration);
        }
        else
        {
            transitionAnimator.Play(stateName, 0, loadPoint);
            transitionAnimator.speed = 1f;
            yield return new WaitForSecondsRealtime(duration * (1f - loadPoint));
        }

        Finish();
    }

    private void Finish()
    {
        transitionAnimator.speed = 0f;
        transitionImage.rectTransform.anchoredPosition = Vector2.zero;
        transitionImage.gameObject.SetActive(false);
        isTransitioning = false;
    }
}
