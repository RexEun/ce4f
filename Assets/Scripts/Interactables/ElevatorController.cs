using System.Collections;
using TMPro;
using UnityEngine;
using GahyeonCon.Audio;
using GahyeonCon.Core;

namespace GahyeonCon.Interactables
{
    /// <summary>
    /// Handles the Title -> Elevator Doors Close -> Ascend to 4F -> "Ding!" -> Doors Open sequence.
    /// </summary>
    public class ElevatorController : MonoBehaviour
    {
        [Header("Door Transforms")]
        [SerializeField] private Transform leftDoor;
        [SerializeField] private Transform rightDoor;
        [SerializeField] private Vector3 leftOpenOffset = new Vector3(0f, 0f, -1.25f);
        [SerializeField] private Vector3 rightOpenOffset = new Vector3(0f, 0f, 1.25f);
        [SerializeField] private float doorAnimDuration = 0.85f;

        [Header("Display & UI")]
        [SerializeField] private TextMeshPro floorDisplayText;
        [SerializeField] private GameObject titleCanvasRoot;
        [SerializeField] private Transform elevatorCabin;

        [Header("Ride Timing")]
        [SerializeField] private float ascendDuration = 2.4f;

        private Vector3 _leftClosedPos;
        private Vector3 _rightClosedPos;
        private Vector3 _leftOpenPos;
        private Vector3 _rightOpenPos;

        private void Awake()
        {
            CacheDoorPositions();
        }

        public void SetReferences(
            Transform left,
            Transform right,
            TextMeshPro floorText,
            GameObject titleRoot,
            Transform cabin)
        {
            leftDoor = left;
            rightDoor = right;
            floorDisplayText = floorText;
            titleCanvasRoot = titleRoot;
            elevatorCabin = cabin;
            CacheDoorPositions();
        }

        private void CacheDoorPositions()
        {
            if (leftDoor != null)
            {
                _leftClosedPos = leftDoor.localPosition;
                _leftOpenPos = _leftClosedPos + leftOpenOffset;
            }
            if (rightDoor != null)
            {
                _rightClosedPos = rightDoor.localPosition;
                _rightOpenPos = _rightClosedPos + rightOpenOffset;
            }
        }

        private void Start()
        {
            // Start inside closed elevator on 1F so 4F hallway isn't visible until arrival
            SetDoorsImmediate(false);
            if (floorDisplayText != null) floorDisplayText.text = "● 1F";
            if (titleCanvasRoot != null) titleCanvasRoot.SetActive(true);
        }

        public void OnStartButtonPressed()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.StartElevatorSequence();
            }
        }

        public void StartRideToFourthFloor()
        {
            StartCoroutine(RideRoutine());
        }

        private IEnumerator RideRoutine()
        {
            if (titleCanvasRoot != null) titleCanvasRoot.SetActive(false);

            // 1. Ascend from 1F -> 4F with subtle cabin vibration
            Vector3 cabinBasePos = elevatorCabin != null ? elevatorCabin.localPosition : Vector3.zero;
            float elapsed = 0f;
            int lastFloor = 1;
            if (floorDisplayText != null) floorDisplayText.text = "▲ 1F";

            while (elapsed < ascendDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / ascendDuration);
                int currentFloor = Mathf.Clamp(1 + Mathf.FloorToInt(t * 3.2f), 1, 4);

                if (currentFloor != lastFloor)
                {
                    lastFloor = currentFloor;
                    if (floorDisplayText != null) floorDisplayText.text = $"▲ {currentFloor}F";
                }

                if (elevatorCabin != null)
                {
                    float shake = Mathf.Sin(elapsed * 45f) * 0.004f;
                    elevatorCabin.localPosition = cabinBasePos + new Vector3(shake, shake * 0.5f, 0f);
                }

                yield return null;
            }

            if (elevatorCabin != null) elevatorCabin.localPosition = cabinBasePos;
            if (floorDisplayText != null) floorDisplayText.text = "● 4F";

            // 3. Play "띵!" sound
            if (GameManager.Instance != null)
            {
                GameManager.Instance.PlaySfx(ProceduralAudioLibrary.ElevatorDing, 0.95f);
            }

            yield return new WaitForSeconds(0.45f);

            // 4. Open doors and start gameplay
            yield return AnimateDoors(open: true);

            if (GameManager.Instance != null)
            {
                GameManager.Instance.BeginGameplay();
            }
        }

        private IEnumerator AnimateDoors(bool open)
        {
            if (leftDoor == null || rightDoor == null) yield break;

            Vector3 lStart = leftDoor.localPosition;
            Vector3 rStart = rightDoor.localPosition;
            Vector3 lTarget = open ? _leftOpenPos : _leftClosedPos;
            Vector3 rTarget = open ? _rightOpenPos : _rightClosedPos;

            float elapsed = 0f;
            while (elapsed < doorAnimDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / doorAnimDuration));
                leftDoor.localPosition = Vector3.Lerp(lStart, lTarget, t);
                rightDoor.localPosition = Vector3.Lerp(rStart, rTarget, t);
                yield return null;
            }

            leftDoor.localPosition = lTarget;
            rightDoor.localPosition = rTarget;
        }

        private void SetDoorsImmediate(bool open)
        {
            if (leftDoor != null) leftDoor.localPosition = open ? _leftOpenPos : _leftClosedPos;
            if (rightDoor != null) rightDoor.localPosition = open ? _rightOpenPos : _rightClosedPos;
        }
    }
}
