using UnityEngine;
using GahyeonCon.Audio;
using GahyeonCon.Core;

namespace GahyeonCon.Interactables
{
    /// <summary>
    /// Bullseye target placed in hallways that awards bonus points when shot.
    /// </summary>
    public class ShootableTarget : MonoBehaviour, IShootable
    {
        [SerializeField] private int bonusPoints = 250;
        [SerializeField] private float bobAmplitude = 0.08f;
        [SerializeField] private float bobSpeed = 2.2f;

        private Vector3 _basePos;
        private bool _destroyed;

        private void Start()
        {
            _basePos = transform.position;
        }

        private void Update()
        {
            if (_destroyed) return;
            transform.position = _basePos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed) * bobAmplitude);
        }

        public void OnShot(Vector3 hitPoint, Vector3 hitNormal)
        {
            if (_destroyed) return;
            _destroyed = true;

            if (GameManager.Instance != null)
            {
                GameManager.Instance.AddBonusScore(bonusPoints, "타겟 명중!");
                GameManager.Instance.PlaySfx(ProceduralAudioLibrary.TargetHit, 0.9f);
            }

            SpawnHitBurst(hitPoint);
            Destroy(gameObject);
        }

        private void SpawnHitBurst(Vector3 center)
        {
            for (int i = 0; i < 6; i++)
            {
                GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.transform.position = center;
                piece.transform.localScale = Vector3.one * 0.10f;
                Destroy(piece.GetComponent<Collider>());
                Rigidbody rb = piece.AddComponent<Rigidbody>();
                rb.AddForce((Random.insideUnitSphere + Vector3.up * 0.5f) * 4.5f, ForceMode.Impulse);
                Destroy(piece, 1.2f);
            }
        }
    }
}
