using System.Collections;
using UnityEngine;
using GahyeonCon.Audio;
using GahyeonCon.Core;
using GahyeonCon.Player;

namespace GahyeonCon.Interactables
{
    /// <summary>
    /// Escape window + descender (완강기) at the right end of the hallway (replacing the old staircase).
    /// </summary>
    public class EscapeWindowInteractable : MonoBehaviour, IInteractable
    {
        [Header("Escape References")]
        [SerializeField] private Transform windowSash;
        [SerializeField] private Transform exteriorStartPoint;
        [SerializeField] private float descentDepth = 12f;
        [SerializeField] private float descentDuration = 2.8f;

        private bool _escaping;

        public void Configure(Transform sash, Transform exteriorPoint)
        {
            windowSash = sash;
            exteriorStartPoint = exteriorPoint;
        }

        public string GetPromptText()
        {
            if (_escaping) return "완강기로 탈출 중...";

            if (GameManager.Instance != null)
            {
                if (!GameManager.Instance.HasAllDescenderParts)
                {
                    return $"완강기 부품이 부족합니다! 빈 연구실에서 부품을 모으세요 ({GameManager.Instance.CollectedParts}/{GameManager.Instance.RequiredParts})";
                }
                if (!GameManager.Instance.HasKnockedAnyDoor)
                {
                    return "먼저 교수님 연구실 문을 두드리고(벨튀) 오세요!";
                }
            }

            return "[E / 클릭 / 트리거] 창문 열고 완강기로 탈출!";
        }

        public bool CanInteract()
        {
            return !_escaping
                   && GameManager.Instance != null
                   && GameManager.Instance.CurrentState == GameState.Playing
                   && GameManager.Instance.HasAllDescenderParts
                   && GameManager.Instance.HasKnockedAnyDoor;
        }

        public void Interact()
        {
            if (!CanInteract()) return;

            _escaping = true;
            GameManager.Instance.TriggerEscape();
            StartCoroutine(DescendRoutine());
        }

        private IEnumerator DescendRoutine()
        {
            // 1. Open window sash
            if (windowSash != null)
            {
                Vector3 openStart = windowSash.localPosition;
                Vector3 openEnd = openStart + Vector3.up * 1.1f;
                float t = 0f;
                while (t < 0.35f)
                {
                    t += Time.deltaTime;
                    windowSash.localPosition = Vector3.Lerp(openStart, openEnd, t / 0.35f);
                    yield return null;
                }
            }

            PlayerRigController player = FindFirstObjectByType<PlayerRigController>();
            CharacterController cc = player != null ? player.GetComponent<CharacterController>() : null;
            if (cc != null) cc.enabled = false;

            // 2. Move player out the window to the descender start point
            if (player != null && exteriorStartPoint != null)
            {
                Vector3 startPos = player.transform.position;
                Vector3 outPos = exteriorStartPoint.position;
                float t = 0f;
                while (t < 0.45f)
                {
                    t += Time.deltaTime;
                    player.transform.position = Vector3.Lerp(startPos, outPos, Mathf.SmoothStep(0f, 1f, t / 0.45f));
                    yield return null;
                }
                player.transform.position = outPos;
            }

            // 3. Descend down 4 floors on the 완강기
            GameManager.Instance.PlaySfx(ProceduralAudioLibrary.EscapeWind, 0.85f);
            if (player != null)
            {
                Vector3 topPos = player.transform.position;
                Vector3 bottomPos = topPos + Vector3.down * descentDepth;
                float elapsed = 0f;
                while (elapsed < descentDuration)
                {
                    elapsed += Time.deltaTime;
                    float progress = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / descentDuration));
                    player.transform.position = Vector3.Lerp(topPos, bottomPos, progress);
                    yield return null;
                }
                player.transform.position = bottomPos;
            }

            GameManager.Instance.TriggerVictory();
        }
    }
}
