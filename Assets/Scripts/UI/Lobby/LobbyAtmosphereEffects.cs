using System.Collections;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NeoSurvive.UI
{
    public sealed class LobbyAtmosphereEffects : MonoBehaviour
    {
        [Header("Title")]
        [SerializeField] private Color titleGlowColor = new Color(0.35f, 0.95f, 1f, 1f);
        [SerializeField, Min(0.1f)] private float titleEntranceDuration = 0.65f;
        [SerializeField, Min(1f)] private float titlePulseDuration = 2.8f;
        [SerializeField, Min(1f)] private float glitchIntervalMin = 5f;
        [SerializeField, Min(1f)] private float glitchIntervalMax = 9f;

        [Header("Menu Buttons")]
        [SerializeField] private float buttonStartOffsetX = -150f;
        [SerializeField, Min(0.1f)] private float buttonMoveDuration = 0.5f;
        [SerializeField, Min(0f)] private float buttonStagger = 0.09f;

        private TextMeshProUGUI title;
        private CanvasGroup titleCanvasGroup;
        private Color titleBaseColor;
        private Vector3 titleBaseScale;
        private Coroutine titleGlitchRoutine;
        private RectTransform[] menuButtons;
        private Vector2[] menuButtonPositions;

        private void Awake()
        {
            title = FindSceneComponent<TextMeshProUGUI>("GameNameText");

            if (title != null)
            {
                titleBaseColor = title.color;
                titleBaseScale = title.rectTransform.localScale;
                titleCanvasGroup = title.GetComponent<CanvasGroup>();
                if (titleCanvasGroup == null)
                    titleCanvasGroup = title.gameObject.AddComponent<CanvasGroup>();
            }

            Transform container = FindSceneTransform("ButtonContainer");
            if (container != null)
            {
                Button[] buttons = container.GetComponentsInChildren<Button>(true);
                menuButtons = new RectTransform[buttons.Length];
                menuButtonPositions = new Vector2[buttons.Length];
                for (int i = 0; i < buttons.Length; i++)
                {
                    menuButtons[i] = buttons[i].transform as RectTransform;
                    menuButtonPositions[i] = menuButtons[i].anchoredPosition;
                }
            }
        }

        private void OnEnable()
        {
            PlayTitle();
            PlayButtons();
        }

        private void OnDisable()
        {
            if (titleGlitchRoutine != null)
                StopCoroutine(titleGlitchRoutine);
            titleGlitchRoutine = null;

            title?.DOKill();
            if (title != null)
                title.rectTransform.DOKill();
            titleCanvasGroup?.DOKill();

            if (menuButtons != null)
            {
                for (int i = 0; i < menuButtons.Length; i++)
                {
                    menuButtons[i]?.DOKill();
                    if (menuButtons[i] != null) menuButtons[i].anchoredPosition = menuButtonPositions[i];
                }
            }

            if (title != null)
            {
                title.color = titleBaseColor;
                title.rectTransform.localScale = titleBaseScale;
            }
            if (titleCanvasGroup != null)
                titleCanvasGroup.alpha = 1f;
        }

        private void PlayButtons()
        {
            if (menuButtons == null) return;

            for (int i = 0; i < menuButtons.Length; i++)
            {
                RectTransform button = menuButtons[i];
                if (button == null) continue;
                button.DOKill();
                button.anchoredPosition = menuButtonPositions[i] + Vector2.right * buttonStartOffsetX;
                button.DOAnchorPos(menuButtonPositions[i], buttonMoveDuration)
                    .SetDelay(i * buttonStagger)
                    .SetEase(Ease.OutBack, 1.15f)
                    .SetUpdate(true);
            }
        }

        private void PlayTitle()
        {
            if (title == null || titleCanvasGroup == null) return;

            title.DOKill();
            title.rectTransform.DOKill();
            titleCanvasGroup.DOKill();

            titleCanvasGroup.alpha = 0f;
            title.rectTransform.localScale = titleBaseScale * 0.96f;

            DOTween.Sequence()
                .Append(titleCanvasGroup.DOFade(1f, titleEntranceDuration))
                .Join(title.rectTransform.DOScale(titleBaseScale, titleEntranceDuration).SetEase(Ease.OutCubic))
                .SetUpdate(true);

            title.DOColor(titleGlowColor, titlePulseDuration)
                .SetLoops(-1, LoopType.Yoyo)
                .SetEase(Ease.InOutSine)
                .SetUpdate(true);

            titleGlitchRoutine = StartCoroutine(PlayTitleGlitch());
        }

        private IEnumerator PlayTitleGlitch()
        {
            while (isActiveAndEnabled)
            {
                yield return new WaitForSecondsRealtime(Random.Range(glitchIntervalMin, glitchIntervalMax));
                if (titleCanvasGroup == null) continue;

                titleCanvasGroup.alpha = 0.45f;
                yield return new WaitForSecondsRealtime(0.035f);
                titleCanvasGroup.alpha = 1f;
                yield return new WaitForSecondsRealtime(0.04f);
                titleCanvasGroup.alpha = 0.72f;
                yield return new WaitForSecondsRealtime(0.025f);
                titleCanvasGroup.alpha = 1f;
            }
        }

        private static T FindSceneComponent<T>(string objectName) where T : Component
        {
            Transform target = FindSceneTransform(objectName);
            return target != null ? target.GetComponent<T>() : null;
        }

        private static Transform FindSceneTransform(string objectName)
        {
            foreach (Transform candidate in FindObjectsOfType<Transform>(true))
            {
                if (candidate.name == objectName)
                    return candidate;
            }
            return null;
        }
    }
}
