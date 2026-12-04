using UnityEngine;
using GahyeonCon.Audio;
using GahyeonCon.Core;
using GahyeonCon.Player;

namespace GahyeonCon.Interactables
{
    /// <summary>
    /// Collectible descender (완강기) part placed inside empty rooms.
    /// Can be picked up by walking near it or pressing Interact.
    /// </summary>
    public class DescenderPartPickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private string partName = "완강기 부품";
        [SerializeField] private int bonusPoints = 200;
        [SerializeField] private Transform visualRoot;

        private bool _collected;
        private Vector3 _baseLocalPos;

        public void Configure(string pName, Transform visual)
        {
            partName = pName;
            visualRoot = visual;
            if (visualRoot != null)
            {
                _baseLocalPos = visualRoot.localPosition;
            }
        }

        private void Start()
        {
            if (visualRoot != null)
            {
                _baseLocalPos = visualRoot.localPosition;
            }
        }

        private void Update()
        {
            if (_collected || visualRoot == null) return;
            visualRoot.Rotate(Vector3.up, 75f * Time.deltaTime, Space.World);
            visualRoot.localPosition = _baseLocalPos + Vector3.up * (Mathf.Sin(Time.time * 2.8f) * 0.08f);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_collected) return;
            if (other.GetComponentInParent<PlayerRigController>() != null)
            {
                Collect();
            }
        }

        public string GetPromptText()
        {
            return $"[E / 클릭 / 트리거] {partName} 획득";
        }

        public bool CanInteract()
        {
            return !_collected && GameManager.Instance != null && GameManager.Instance.CurrentState == GameState.Playing;
        }

        public void Interact()
        {
            if (CanInteract())
            {
                Collect();
            }
        }

        private void Collect()
        {
            if (_collected) return;
            _collected = true;

            if (GameManager.Instance != null)
            {
                GameManager.Instance.CollectDescenderPart(partName, bonusPoints);
                GameManager.Instance.PlaySfx(ProceduralAudioLibrary.TargetHit, 0.95f, 1.15f);
            }

            Destroy(gameObject);
        }
    }
}
