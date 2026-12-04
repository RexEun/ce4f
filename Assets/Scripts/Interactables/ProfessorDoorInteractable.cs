using System.Collections;
using UnityEngine;
using GahyeonCon.AI;
using GahyeonCon.Audio;
using GahyeonCon.Core;

namespace GahyeonCon.Interactables
{
    /// <summary>
    /// Professor office door supporting rapid knock mashing ("쿵쿵쿵").
    /// First knock starts a short grace period before the door swings open and the professor chases.
    /// </summary>
    public class ProfessorDoorInteractable : MonoBehaviour, IInteractable
    {
        [Header("Office Info")]
        [SerializeField] private string professorName = "김진석 교수님";
        [SerializeField] private int pointsPerKnock = 100;
        [SerializeField] private float graceDuration = 2.5f;

        [Header("References")]
        [SerializeField] private Transform doorPivot;
        [SerializeField] private ProfessorAI assignedProfessor;

        private bool _knockStarted;
        private bool _doorOpened;
        private float _graceTimer;
        private int _localKnockCount;
        private Quaternion _closedRot;
        private Coroutine _shakeCoroutine;

        private void Awake()
        {
            if (doorPivot != null)
            {
                _closedRot = doorPivot.localRotation;
            }
        }

        public void Configure(string profName, Transform pivot, ProfessorAI professor)
        {
            professorName = profName;
            doorPivot = pivot;
            assignedProfessor = professor;
            if (doorPivot != null)
            {
                _closedRot = doorPivot.localRotation;
            }
        }

        private void Update()
        {
            if (!_knockStarted || _doorOpened) return;

            _graceTimer -= Time.deltaTime;
            if (GameManager.Instance != null)
            {
                GameManager.Instance.SetGraceTimerRemaining(_graceTimer);
            }

            if (_graceTimer <= 0f)
            {
                OpenDoorAndReleaseProfessor();
            }
        }

        public string GetPromptText()
        {
            if (_doorOpened)
            {
                return $"{professorName}이(가) 이미 나왔습니다! 도망치세요!";
            }

            if (_knockStarted)
            {
                return $"[연타!] {professorName} 문 두드리기 ({_localKnockCount}회 | +{pointsPerKnock}점) - {_graceTimer:0.0}초 후 문 열림!";
            }

            return $"[E / 클릭 / 트리거] {professorName} 연구실 벨튀하기";
        }

        public bool CanInteract()
        {
            return !_doorOpened && GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Playing;
        }

        public void Interact()
        {
            if (!CanInteract()) return;

            if (!_knockStarted)
            {
                _knockStarted = true;
                _graceTimer = graceDuration;
            }

            _localKnockCount++;
            GameManager.Instance.RegisterKnock(pointsPerKnock);

            float randomPitch = Random.Range(0.92f, 1.12f);
            GameManager.Instance.PlaySfx(ProceduralAudioLibrary.DoorKnock, 0.95f, randomPitch);

            if (_shakeCoroutine != null) StopCoroutine(_shakeCoroutine);
            _shakeCoroutine = StartCoroutine(KnockShakeRoutine());
        }

        private IEnumerator KnockShakeRoutine()
        {
            if (doorPivot == null) yield break;

            doorPivot.localRotation = _closedRot * Quaternion.Euler(0f, 5f, 0f);
            yield return new WaitForSeconds(0.05f);
            doorPivot.localRotation = _closedRot * Quaternion.Euler(0f, -3f, 0f);
            yield return new WaitForSeconds(0.04f);
            doorPivot.localRotation = _closedRot;
        }

        private void OpenDoorAndReleaseProfessor()
        {
            _doorOpened = true;
            if (GameManager.Instance != null)
            {
                GameManager.Instance.SetGraceTimerRemaining(0f);
                GameManager.Instance.PlaySfx(ProceduralAudioLibrary.DoorOpen, 0.8f);
                GameManager.Instance.NotifyProfessorChaseStarted();
            }

            StartCoroutine(SwingDoorOpenRoutine());

            if (assignedProfessor != null)
            {
                assignedProfessor.ActivateChase();
            }
        }

        private IEnumerator SwingDoorOpenRoutine()
        {
            if (doorPivot == null) yield break;

            Quaternion startRot = doorPivot.localRotation;
            Quaternion targetRot = _closedRot * Quaternion.Euler(0f, 95f, 0f);
            float elapsed = 0f;
            float duration = 0.35f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                doorPivot.localRotation = Quaternion.Slerp(startRot, targetRot, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }
            doorPivot.localRotation = targetRot;
        }
    }
}
