using System.Collections;
using UnityEngine;
using GahyeonCon.Audio;
using GahyeonCon.Core;

namespace GahyeonCon.Interactables
{
    /// <summary>
    /// Standard openable/closable door for non-professor rooms (empty labs, offices, storage, etc.).
    /// </summary>
    public class NormalDoorInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private string roomName = "방";
        [SerializeField] private Transform doorPivot;
        [SerializeField] private float openAngle = 95f;

        private bool _isOpen;
        private bool _animating;
        private Quaternion _closedRot;

        private void Awake()
        {
            if (doorPivot != null)
            {
                _closedRot = doorPivot.localRotation;
            }
        }

        public void Configure(string rName, Transform pivot)
        {
            roomName = rName;
            doorPivot = pivot;
            if (doorPivot != null)
            {
                _closedRot = doorPivot.localRotation;
            }
        }

        public string GetPromptText()
        {
            return _isOpen
                ? $"[E / 클릭 / 트리거] {roomName} 문 닫기"
                : $"[E / 클릭 / 트리거] {roomName} 문 열기";
        }

        public bool CanInteract()
        {
            return !_animating && GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Playing;
        }

        public void Interact()
        {
            if (!CanInteract()) return;

            _isOpen = !_isOpen;
            GameManager.Instance.PlaySfx(ProceduralAudioLibrary.DoorOpen, 0.7f);
            StartCoroutine(AnimateDoor(_isOpen));
        }

        private IEnumerator AnimateDoor(bool open)
        {
            if (doorPivot == null) yield break;
            _animating = true;

            Quaternion start = doorPivot.localRotation;
            Quaternion target = open ? _closedRot * Quaternion.Euler(0f, openAngle, 0f) : _closedRot;
            float elapsed = 0f;
            float duration = 0.28f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                doorPivot.localRotation = Quaternion.Slerp(start, target, Mathf.Clamp01(elapsed / duration));
                yield return null;
            }

            doorPivot.localRotation = target;
            _animating = false;
        }
    }
}
