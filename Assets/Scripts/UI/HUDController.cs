using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using GahyeonCon.Core;
using GahyeonCon.Player;

namespace GahyeonCon.UI
{
    /// <summary>
    /// Displays top HUD (Score, Time, Knocks, Objective/Grace Timer, Interaction Prompt)
    /// and Victory/GameOver result panel. Works on both Desktop and VR.
    /// </summary>
    public class HUDController : MonoBehaviour
    {
        [Header("HUD Text Elements")]
        [SerializeField] private TextMeshProUGUI scoreText;
        [SerializeField] private TextMeshProUGUI timeText;
        [SerializeField] private TextMeshProUGUI statusText;
        [SerializeField] private CanvasGroup objectiveBannerGroup;
        [SerializeField] private TextMeshProUGUI objectiveBannerText;
        [SerializeField] private TextMeshProUGUI promptText;
        [SerializeField] private GameObject promptBackdrop;
        [SerializeField] private GameObject hudPanel;
        [SerializeField] private GameObject crosshair;

        [Header("Hitmarker & Score Popup")]
        [SerializeField] private GameObject hitmarkerObj;
        [SerializeField] private TextMeshProUGUI scorePopupText;
        [SerializeField] private CanvasGroup scorePopupGroup;
        [SerializeField] private CanvasGroup sprintSealOverlayGroup;

        [Header("Descender Part Slots")]
        [SerializeField] private Image[] partSlotImages;
        [SerializeField] private TextMeshProUGUI[] partSlotLabels;

        private static readonly Color UncollectedSlotColor = new Color(0.28f, 0.30f, 0.34f, 0.85f);
        private static readonly Color[] CollectedSlotColors =
        {
            new Color(0.95f, 0.78f, 0.20f, 1f), // 로프 (노랑)
            new Color(0.25f, 0.85f, 0.95f, 1f), // 도르래 (하늘)
            new Color(0.95f, 0.35f, 0.25f, 1f), // 안전벨트 (빨강)
            new Color(0.35f, 0.95f, 0.45f, 1f), // 고정 고리 (초록)
        };

        [Header("Rearview Mirror")]
        [SerializeField] private GameObject rearviewPanel;
        [SerializeField] private RawImage rearviewRawImage;
        [SerializeField] private Camera rearviewCamera;

        [Header("Result Panel")]
        [SerializeField] private GameObject resultPanel;
        [SerializeField] private TextMeshProUGUI resultTitleText;
        [SerializeField] private TextMeshProUGUI resultDetailText;
        [SerializeField] private Button restartButton;

        [Header("VR World-Space HUD")]
        [SerializeField] private Canvas rootCanvas;
        [SerializeField] private float vrHudDistance = 1.45f;
        [SerializeField] private float vrHudScale = 0.00185f;

        private PlayerRigController _playerRig;
        private RenderTexture _rearviewRt;
        private bool _rearviewEnabled = true;
        private bool _objectiveShown;
        private Coroutine _hitmarkerRoutine;
        private Coroutine _popupRoutine;

        public void SetReferences(
            Canvas canvas,
            GameObject hudRoot,
            TextMeshProUGUI score,
            TextMeshProUGUI time,
            TextMeshProUGUI status,
            CanvasGroup objBannerGroup,
            TextMeshProUGUI objBannerTxt,
            TextMeshProUGUI prompt,
            GameObject promptBg,
            GameObject crosshairObj,
            GameObject hitmarker,
            TextMeshProUGUI popupText,
            CanvasGroup popupGroup,
            CanvasGroup sealOverlayGroup,
            Image[] partImages,
            TextMeshProUGUI[] partLabels,
            GameObject rearviewRoot,
            RawImage rearviewImg,
            Camera rearviewCam,
            GameObject resultRoot,
            TextMeshProUGUI resTitle,
            TextMeshProUGUI resDetail,
            Button restartBtn)
        {
            rootCanvas = canvas;
            hudPanel = hudRoot;
            scoreText = score;
            timeText = time;
            statusText = status;
            objectiveBannerGroup = objBannerGroup;
            objectiveBannerText = objBannerTxt;
            promptText = prompt;
            promptBackdrop = promptBg;
            crosshair = crosshairObj;
            hitmarkerObj = hitmarker;
            scorePopupText = popupText;
            scorePopupGroup = popupGroup;
            sprintSealOverlayGroup = sealOverlayGroup;
            partSlotImages = partImages;
            partSlotLabels = partLabels;
            rearviewPanel = rearviewRoot;
            rearviewRawImage = rearviewImg;
            rearviewCamera = rearviewCam;
            resultPanel = resultRoot;
            resultTitleText = resTitle;
            resultDetailText = resDetail;
            restartButton = restartBtn;
        }

        private void Start()
        {
            _playerRig = FindFirstObjectByType<PlayerRigController>();
            if (resultPanel != null) resultPanel.SetActive(false);
            if (restartButton != null)
            {
                restartButton.onClick.RemoveAllListeners();
                restartButton.onClick.AddListener(() => GameManager.Instance?.RestartGame());
            }

            if (rearviewCamera != null && rearviewRawImage != null)
            {
                _rearviewRt = new RenderTexture(320, 180, 16, RenderTextureFormat.Default);
                _rearviewRt.Create();
                rearviewCamera.targetTexture = _rearviewRt;
                rearviewRawImage.texture = _rearviewRt;
            }

            if (hitmarkerObj != null) hitmarkerObj.SetActive(false);
            if (scorePopupGroup != null) scorePopupGroup.gameObject.SetActive(false);
            if (sprintSealOverlayGroup != null) sprintSealOverlayGroup.gameObject.SetActive(false);
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnScoreFeedback += HandleScoreFeedback;
            }
        }

        private void OnDestroy()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnScoreFeedback -= HandleScoreFeedback;
            }
            if (_rearviewRt != null)
            {
                if (rearviewCamera != null) rearviewCamera.targetTexture = null;
                _rearviewRt.Release();
                Destroy(_rearviewRt);
            }
        }

        private void Update()
        {
            UpdateCanvasModeForXr();

            if (GameManager.Instance == null) return;

            GameState state = GameManager.Instance.CurrentState;
            bool showGameplayHud = state == GameState.Playing || state == GameState.Escaping;

            if (hudPanel != null) hudPanel.SetActive(showGameplayHud);
            if (crosshair != null) crosshair.SetActive(state == GameState.Playing && !XRSettings.isDeviceActive);

            if (showGameplayHud)
            {
                if (state == GameState.Playing && !_objectiveShown)
                {
                    _objectiveShown = true;
                    StartCoroutine(ShowAndFadeObjectiveBanner());
                }

                if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
                {
                    _rearviewEnabled = !_rearviewEnabled;
                }
                if (rearviewPanel != null) rearviewPanel.SetActive(_rearviewEnabled);
                if (rearviewCamera != null)
                {
                    if (XRSettings.isDeviceActive && _rearviewEnabled && _playerRig != null && _playerRig.PlayerCamera != null)
                    {
                        // Follow actual VR head yaw and render at ~24fps for smooth Quest 2 performance
                        rearviewCamera.enabled = false;
                        Transform camT = _playerRig.PlayerCamera.transform;
                        Vector3 flatFwd = camT.forward;
                        flatFwd.y = 0f;
                        if (flatFwd.sqrMagnitude > 0.001f) flatFwd.Normalize();
                        else flatFwd = Vector3.forward;

                        rearviewCamera.transform.position = camT.position - flatFwd * 0.45f + Vector3.up * 0.12f;
                        rearviewCamera.transform.rotation = Quaternion.LookRotation(-flatFwd, Vector3.up) * Quaternion.Euler(4f, 0f, 0f);

                        if (Time.frameCount % 3 == 0)
                        {
                            rearviewCamera.Render();
                        }
                    }
                    else
                    {
                        rearviewCamera.enabled = _rearviewEnabled;
                    }
                }
                UpdateGameplayHud();
            }
            else
            {
                if (rearviewCamera != null) rearviewCamera.enabled = false;
            }

            if ((state == GameState.Victory || state == GameState.GameOver) && Keyboard.current != null)
            {
                if (Keyboard.current.rKey.wasPressedThisFrame)
                {
                    GameManager.Instance.RestartGame();
                }
            }
        }

        private void UpdateCanvasModeForXr()
        {
            if (rootCanvas == null || _playerRig == null || _playerRig.PlayerCamera == null) return;

            if (XRSettings.isDeviceActive)
            {
                if (rootCanvas.renderMode != RenderMode.WorldSpace)
                {
                    rootCanvas.renderMode = RenderMode.WorldSpace;
                    RectTransform rt = rootCanvas.GetComponent<RectTransform>();
                    if (rt != null) rt.sizeDelta = new Vector2(1280f, 720f);
                }
                rootCanvas.transform.localScale = Vector3.one * vrHudScale;

                // Freeze canvas in place on Victory/GameOver so VR players can easily aim at RestartButton
                bool isResultScreen = GameManager.Instance != null &&
                    (GameManager.Instance.CurrentState == GameState.Victory || GameManager.Instance.CurrentState == GameState.GameOver);
                if (!isResultScreen)
                {
                    Transform camT = _playerRig.PlayerCamera.transform;
                    rootCanvas.transform.position = camT.position + camT.forward * vrHudDistance;
                    rootCanvas.transform.rotation = Quaternion.LookRotation(camT.forward, Vector3.up);
                }
            }
            else if (rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            }
        }

        private void UpdateGameplayHud()
        {
            GameManager gm = GameManager.Instance;

            if (scoreText != null)
            {
                scoreText.text = $"점수: {gm.Score:N0}  |  벨튀: {gm.KnockCount}회";
            }

            if (timeText != null)
            {
                int mins = Mathf.FloorToInt(gm.ElapsedTime / 60f);
                float secs = gm.ElapsedTime % 60f;
                timeText.text = $"시간: {mins:00}:{secs:00.0}";
            }

            if (statusText != null)
            {
                if (gm.ActiveGraceRemaining > 0f)
                {
                    statusText.gameObject.SetActive(true);
                    statusText.text = $"문 열림까지 {gm.ActiveGraceRemaining:0.0}초! 연타하세요!";
                    statusText.color = new Color(1f, 0.85f, 0.25f);
                }
                else if (gm.IsSprintSealed)
                {
                    statusText.gameObject.SetActive(true);
                    statusText.text = "경고: P 교수님이 달리기를 봉인했습니다!";
                    statusText.color = new Color(1f, 0.35f, 0.35f);
                }
                else
                {
                    statusText.gameObject.SetActive(false);
                }
            }

            if (sprintSealOverlayGroup != null)
            {
                bool sealedNow = gm.IsSprintSealed;
                sprintSealOverlayGroup.gameObject.SetActive(sealedNow);
                if (sealedNow)
                {
                    sprintSealOverlayGroup.alpha = 0.62f + 0.32f * (0.5f + 0.5f * Mathf.Sin(Time.time * 4.5f));
                }
            }

            if (promptText != null && _playerRig != null)
            {
                bool hasTarget = _playerRig.HasInteractableTarget;
                promptText.text = hasTarget ? _playerRig.CurrentPrompt : string.Empty;
                if (promptBackdrop != null) promptBackdrop.SetActive(hasTarget);
            }

            if (partSlotImages != null && gm.CollectedPartFlags != null)
            {
                for (int i = 0; i < partSlotImages.Length && i < gm.CollectedPartFlags.Length; i++)
                {
                    bool collected = gm.CollectedPartFlags[i];
                    if (partSlotImages[i] != null)
                    {
                        partSlotImages[i].color = collected ? CollectedSlotColors[i % CollectedSlotColors.Length] : UncollectedSlotColor;
                    }
                    if (partSlotLabels != null && i < partSlotLabels.Length && partSlotLabels[i] != null)
                    {
                        partSlotLabels[i].color = collected ? Color.black : new Color(0.75f, 0.78f, 0.82f, 0.9f);
                    }
                }
            }
        }

        private void HandleScoreFeedback(int points, string label, bool showHitmarker)
        {
            if (showHitmarker && hitmarkerObj != null)
            {
                if (_hitmarkerRoutine != null) StopCoroutine(_hitmarkerRoutine);
                _hitmarkerRoutine = StartCoroutine(FlashHitmarkerRoutine());
            }

            if (scorePopupText != null && scorePopupGroup != null)
            {
                if (_popupRoutine != null) StopCoroutine(_popupRoutine);
                _popupRoutine = StartCoroutine(ShowScorePopupRoutine(points, label));
            }
        }

        private IEnumerator FlashHitmarkerRoutine()
        {
            hitmarkerObj.SetActive(true);
            yield return new WaitForSeconds(0.14f);
            hitmarkerObj.SetActive(false);
        }

        private IEnumerator ShowScorePopupRoutine(int points, string label)
        {
            scorePopupGroup.gameObject.SetActive(true);
            scorePopupGroup.alpha = 1f;
            scorePopupText.text = string.IsNullOrEmpty(label) ? $"+{points}" : $"+{points}  {label}";

            RectTransform rt = scorePopupGroup.GetComponent<RectTransform>();
            Vector2 startPos = new Vector2(0f, 52f);
            Vector2 endPos = new Vector2(0f, 92f);

            float elapsed = 0f;
            float duration = 0.85f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                if (rt != null) rt.anchoredPosition = Vector2.Lerp(startPos, endPos, t);
                scorePopupGroup.alpha = 1f - Mathf.Pow(t, 2f);
                yield return null;
            }

            scorePopupGroup.gameObject.SetActive(false);
        }

        private IEnumerator ShowAndFadeObjectiveBanner()
        {
            if (objectiveBannerGroup == null) yield break;

            objectiveBannerGroup.gameObject.SetActive(true);
            objectiveBannerGroup.alpha = 1f;

            yield return new WaitForSeconds(3.0f);

            float elapsed = 0f;
            float fadeDuration = 1.0f;
            while (elapsed < fadeDuration)
            {
                elapsed += Time.deltaTime;
                objectiveBannerGroup.alpha = Mathf.Lerp(1f, 0f, Mathf.Clamp01(elapsed / fadeDuration));
                yield return null;
            }

            objectiveBannerGroup.alpha = 0f;
            objectiveBannerGroup.gameObject.SetActive(false);
        }

        public void ShowResult(bool victory, string title, string subtitle)
        {
            if (resultPanel == null) return;
            resultPanel.SetActive(true);

            GameManager gm = GameManager.Instance;
            if (resultTitleText != null)
            {
                resultTitleText.text = title;
                resultTitleText.color = victory ? new Color(0.35f, 1f, 0.55f) : new Color(1f, 0.35f, 0.35f);
            }

            if (resultDetailText != null && gm != null)
            {
                string bestTimeStr = gm.BestTime > 0f ? $"{gm.BestTime:0.0}초" : "-";
                resultDetailText.text =
                    $"{subtitle}\n\n" +
                    $"최종 점수: {gm.Score:N0}점 (최고: {gm.BestScore:N0}점)\n" +
                    $"클리어 시간: {gm.ElapsedTime:0.0}초 (최단: {bestTimeStr})\n" +
                    $"문 두드린 횟수: {gm.KnockCount}회\n\n" +
                    $"[R 키 또는 버튼 클릭으로 다시 시작]";
            }
        }
    }
}
