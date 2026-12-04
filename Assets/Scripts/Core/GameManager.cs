using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;
using GahyeonCon.Audio;

namespace GahyeonCon.Core
{
    public enum GameState
    {
        Title,
        ElevatorRiding,
        Playing,
        Escaping,
        Victory,
        GameOver
    }

    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        [Header("Gameplay Tuning")]
        [SerializeField] private float baseProfessorSpeed = 2.8f;
        [SerializeField] private float speedPerKnock = 0.35f;
        [SerializeField] private float maxProfessorSpeed = 9.5f;
        [SerializeField] private int requiredDescenderParts = 4;

        [Header("References")]
        [SerializeField] private Interactables.ElevatorController elevatorController;
        [SerializeField] private Player.PlayerRigController playerRig;
        [SerializeField] private UI.HUDController hudController;

        public GameState CurrentState { get; private set; } = GameState.Title;
        public int Score { get; private set; }
        public int KnockCount { get; private set; }
        public int CollectedParts { get; private set; }
        public int RequiredParts => requiredDescenderParts;
        public bool HasAllDescenderParts => CollectedParts >= requiredDescenderParts;
        public bool[] CollectedPartFlags { get; private set; } = new bool[4];
        public float ElapsedTime { get; private set; }
        public bool HasKnockedAnyDoor => KnockCount > 0;
        public int BestScore { get; private set; }
        public float BestTime { get; private set; }
        public float ActiveGraceRemaining { get; private set; }
        public bool IsProfessorChasing { get; private set; }
        public bool IsSprintSealed { get; private set; }

        private AudioSource _sfxSource;
        private AudioSource _bgmSource;
        private float _heartbeatTimer;
        private float _closestChaserDist = float.MaxValue;
        private readonly List<UnityEngine.XR.InputDevice> _hapticDevices = new List<UnityEngine.XR.InputDevice>();

        public event Action<GameState> OnStateChanged;
        public event Action<int, string, bool> OnScoreFeedback;

        private const string BestScoreKey = "GahyeonCon_BestScore";
        private const string BestTimeKey = "GahyeonCon_BestTime";

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            BestScore = PlayerPrefs.GetInt(BestScoreKey, 0);
            BestTime = PlayerPrefs.GetFloat(BestTimeKey, 0f);

            _sfxSource = gameObject.AddComponent<AudioSource>();
            _sfxSource.spatialBlend = 0f;
            _sfxSource.playOnAwake = false;

            _bgmSource = gameObject.AddComponent<AudioSource>();
            _bgmSource.spatialBlend = 0f;
            _bgmSource.playOnAwake = false;
            _bgmSource.loop = true;
            _bgmSource.volume = 0.45f;
        }

        private void Start()
        {
            SetState(GameState.Title);
            if (playerRig != null)
            {
                playerRig.SetControlEnabled(false);
            }
        }

        private void Update()
        {
            if (CurrentState == GameState.Playing)
            {
                ElapsedTime += Time.deltaTime;
                UpdateHeartbeatAndHaptics();
                _closestChaserDist = float.MaxValue;
            }
        }

        public void ReportChaserDistance(float dist)
        {
            if (dist < _closestChaserDist)
            {
                _closestChaserDist = dist;
            }
        }

        private void UpdateHeartbeatAndHaptics()
        {
            if (!IsProfessorChasing || _closestChaserDist > 10.5f) return;

            float proximity = Mathf.Clamp01(1f - (_closestChaserDist - 1.5f) / 9.0f);
            float interval = Mathf.Lerp(1.05f, 0.34f, proximity);

            _heartbeatTimer -= Time.deltaTime;
            if (_heartbeatTimer <= 0f)
            {
                _heartbeatTimer = interval;
                float vol = Mathf.Lerp(0.28f, 0.90f, proximity);
                PlaySfx(ProceduralAudioLibrary.HeartbeatThump, vol, 1f);
                SendVrHaptic(XRNode.LeftHand, Mathf.Lerp(0.15f, 0.65f, proximity), 0.08f);
                SendVrHaptic(XRNode.RightHand, Mathf.Lerp(0.15f, 0.65f, proximity), 0.08f);
            }
        }

        public void SendVrHaptic(XRNode node, float amplitude, float duration)
        {
            if (!XRSettings.isDeviceActive) return;
            InputDevices.GetDevicesAtXRNode(node, _hapticDevices);
            foreach (var dev in _hapticDevices)
            {
                if (dev.TryGetHapticCapabilities(out HapticCapabilities caps) && caps.supportsImpulse)
                {
                    dev.SendHapticImpulse(0u, amplitude, duration);
                }
            }
        }

        public void SetReferences(
            Interactables.ElevatorController elevator,
            Player.PlayerRigController player,
            UI.HUDController hud)
        {
            elevatorController = elevator;
            playerRig = player;
            hudController = hud;
        }

        public void StartElevatorSequence()
        {
            if (CurrentState != GameState.Title) return;

            SetState(GameState.ElevatorRiding);
            if (playerRig != null) playerRig.SetControlEnabled(false);
            if (elevatorController != null)
            {
                elevatorController.StartRideToFourthFloor();
            }
            else
            {
                BeginGameplay();
            }
        }

        public void BeginGameplay()
        {
            Score = 0;
            KnockCount = 0;
            CollectedParts = 0;
            CollectedPartFlags = new bool[4];
            ElapsedTime = 0f;
            ActiveGraceRemaining = 0f;
            IsProfessorChasing = false;
            IsSprintSealed = false;

            SetState(GameState.Playing);
            if (playerRig != null)
            {
                playerRig.SetControlEnabled(true);
            }
        }

        public void RegisterKnock(int points)
        {
            if (CurrentState != GameState.Playing) return;

            KnockCount++;
            Score += points;
            SendVrHaptic(XRNode.RightHand, 0.45f, 0.06f);
            OnScoreFeedback?.Invoke(points, "벨튀!", true);
        }

        public void AddBonusScore(int points, string reason = "")
        {
            if (CurrentState != GameState.Playing) return;
            Score += points;
            SendVrHaptic(XRNode.RightHand, 0.35f, 0.05f);
            OnScoreFeedback?.Invoke(points, reason, true);
        }

        public void CollectDescenderPart(string partName, int bonusPoints)
        {
            if (CurrentState != GameState.Playing) return;
            CollectedParts++;
            Score += bonusPoints;

            if (partName.Contains("로프")) CollectedPartFlags[0] = true;
            else if (partName.Contains("도르래")) CollectedPartFlags[1] = true;
            else if (partName.Contains("벨트")) CollectedPartFlags[2] = true;
            else if (partName.Contains("고리")) CollectedPartFlags[3] = true;

            SendVrHaptic(XRNode.LeftHand, 0.5f, 0.1f);
            OnScoreFeedback?.Invoke(bonusPoints, $"{partName} 획득!", false);
        }

        public void SetGraceTimerRemaining(float seconds)
        {
            ActiveGraceRemaining = Mathf.Max(0f, seconds);
        }

        public void NotifyProfessorChaseStarted()
        {
            if (!IsProfessorChasing)
            {
                IsProfessorChasing = true;
                PlaySfx(ProceduralAudioLibrary.ProfessorAlert, 0.85f);
                if (_bgmSource != null && ProceduralAudioLibrary.ChaseBgmLoop != null)
                {
                    _bgmSource.clip = ProceduralAudioLibrary.ChaseBgmLoop;
                    _bgmSource.Play();
                }
            }
        }

        public void SealPlayerSprint()
        {
            IsSprintSealed = true;
        }

        public float GetProfessorSpeed()
        {
            return Mathf.Min(maxProfessorSpeed, baseProfessorSpeed + KnockCount * speedPerKnock);
        }

        public void TriggerEscape()
        {
            if (CurrentState != GameState.Playing) return;

            if (_bgmSource != null && _bgmSource.isPlaying) _bgmSource.Stop();
            SetState(GameState.Escaping);
            if (playerRig != null) playerRig.SetControlEnabled(false);
        }

        public void TriggerVictory()
        {
            if (CurrentState != GameState.Escaping && CurrentState != GameState.Playing) return;

            // Bonus points for fast escape
            int timeBonus = Mathf.Max(0, Mathf.RoundToInt((120f - ElapsedTime) * 10f));
            Score += timeBonus;

            if (Score > BestScore)
            {
                BestScore = Score;
                PlayerPrefs.SetInt(BestScoreKey, BestScore);
            }
            if (BestTime <= 0f || ElapsedTime < BestTime)
            {
                BestTime = ElapsedTime;
                PlayerPrefs.SetFloat(BestTimeKey, BestTime);
            }
            PlayerPrefs.Save();

            PlaySfx(ProceduralAudioLibrary.VictoryChime, 0.9f);
            SetState(GameState.Victory);
            if (hudController != null)
            {
                hudController.ShowResult(true, "탈출 성공!", $"완강기를 타고 무사히 탈출했습니다! (시간 보너스 +{timeBonus})");
            }
        }

        public void TriggerGameOver(string professorName)
        {
            if (CurrentState != GameState.Playing) return;

            if (_bgmSource != null && _bgmSource.isPlaying) _bgmSource.Stop();
            SetState(GameState.GameOver);
            if (playerRig != null) playerRig.SetControlEnabled(false);
            StartCoroutine(GtaBustedRoutine(professorName));
        }

        private IEnumerator GtaBustedRoutine(string professorName)
        {
            PlaySfx(ProceduralAudioLibrary.GameOverBuzz, 0.95f);

            Time.timeScale = 0.25f;
            Time.fixedDeltaTime = 0.02f * Time.timeScale;

            GameObject fallenBody = null;
            Camera cam = playerRig != null ? playerRig.PlayerCamera : null;

            if (!XRSettings.isDeviceActive && playerRig != null && cam != null)
            {
                // Hide floating 1st-person arms/blaster and spawn a complete 3D body that collapses onto the floor
                playerRig.SetFirstPersonArmsVisible(false);
                fallenBody = SpawnFallenPlayerBody(playerRig.transform.position, playerRig.transform.rotation);
                Quaternion bodyStartRot = playerRig.transform.rotation;
                Quaternion bodyFallenRot = playerRig.transform.rotation * Quaternion.Euler(86f, 12f, 0f);

                Vector3 focusPoint = playerRig.transform.position + Vector3.up * 0.4f;
                Vector3 camStart = cam.transform.position;
                Quaternion rotStart = cam.transform.rotation;

                Vector3 backDir = (-playerRig.transform.forward + playerRig.transform.right * 0.45f).normalized;
                Vector3 camTarget = focusPoint + backDir * 2.5f + Vector3.up * 1.45f;
                if (Physics.Linecast(focusPoint, camTarget, out RaycastHit wallHit))
                {
                    camTarget = wallHit.point - backDir * 0.25f;
                }

                // Detach camera briefly for cinematic pull-back
                cam.transform.SetParent(null, true);

                float elapsed = 0f;
                float duration = 1.65f;
                while (elapsed < duration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));

                    if (fallenBody != null)
                    {
                        float fallT = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / 0.75f));
                        fallenBody.transform.rotation = Quaternion.Slerp(bodyStartRot, bodyFallenRot, fallT);
                        fallenBody.transform.position = playerRig.transform.position + Vector3.up * Mathf.Lerp(0f, 0.20f, fallT);
                    }

                    cam.transform.position = Vector3.Lerp(camStart, camTarget, t);
                    Quaternion lookRot = Quaternion.LookRotation(focusPoint - cam.transform.position);
                    cam.transform.rotation = Quaternion.Slerp(rotStart, lookRot * Quaternion.Euler(0f, 0f, -8f), t);
                    yield return null;
                }
            }
            else
            {
                // VR-safe slow motion without forcing camera roll/pullback
                yield return new WaitForSecondsRealtime(1.4f);
            }

            Time.timeScale = 1f;
            Time.fixedDeltaTime = 0.02f;

            if (hudController != null)
            {
                hudController.ShowResult(false, "BUSTED! 교수님께 잡혔습니다!", $"{professorName}에게 붙잡혀 벨튀에 실패했습니다.");
            }
        }

        private GameObject SpawnFallenPlayerBody(Vector3 pos, Quaternion rot)
        {
            GameObject root = new GameObject("FallenPlayerBody");
            root.transform.position = pos;
            root.transform.rotation = rot;

            Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material jacketMat = new Material(lit) { color = new Color(0.18f, 0.24f, 0.36f) };
            Material pantsMat = new Material(lit) { color = new Color(0.15f, 0.16f, 0.20f) };
            Material skinMat = new Material(lit) { color = new Color(0.92f, 0.76f, 0.64f) };
            Material hairMat = new Material(lit) { color = new Color(0.15f, 0.13f, 0.12f) };

            CreateBodyPart("Leg_L", PrimitiveType.Capsule, root.transform, new Vector3(-0.12f, 0.42f, 0f), new Vector3(0.18f, 0.42f, 0.18f), pantsMat);
            CreateBodyPart("Leg_R", PrimitiveType.Capsule, root.transform, new Vector3(0.12f, 0.42f, 0f), new Vector3(0.18f, 0.42f, 0.18f), pantsMat);
            CreateBodyPart("Torso", PrimitiveType.Cube, root.transform, new Vector3(0f, 1.08f, 0f), new Vector3(0.46f, 0.64f, 0.24f), jacketMat);
            CreateBodyPart("Arm_L", PrimitiveType.Capsule, root.transform, new Vector3(-0.31f, 1.04f, 0.08f), new Vector3(0.14f, 0.34f, 0.14f), jacketMat).transform.localRotation = Quaternion.Euler(25f, 0f, -15f);
            CreateBodyPart("Arm_R", PrimitiveType.Capsule, root.transform, new Vector3(0.31f, 1.04f, 0.08f), new Vector3(0.14f, 0.34f, 0.14f), jacketMat).transform.localRotation = Quaternion.Euler(25f, 0f, 15f);
            CreateBodyPart("Head", PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.58f, 0f), new Vector3(0.30f, 0.34f, 0.30f), skinMat);
            CreateBodyPart("Hair", PrimitiveType.Sphere, root.transform, new Vector3(0f, 1.66f, -0.02f), new Vector3(0.32f, 0.22f, 0.31f), hairMat);

            return root;
        }

        private static GameObject CreateBodyPart(string name, PrimitiveType type, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            Destroy(go.GetComponent<Collider>());
            return go;
        }

        public void RestartGame()
        {
            Time.timeScale = 1f;
            Time.fixedDeltaTime = 0.02f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        public void PlaySfx(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            if (clip == null || _sfxSource == null) return;
            _sfxSource.pitch = pitch;
            _sfxSource.PlayOneShot(clip, volume);
        }

        private void SetState(GameState newState)
        {
            CurrentState = newState;
            OnStateChanged?.Invoke(newState);
        }
    }
}
