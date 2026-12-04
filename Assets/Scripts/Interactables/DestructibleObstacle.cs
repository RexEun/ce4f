using System.Collections;
using UnityEngine;
using GahyeonCon.Audio;
using GahyeonCon.Core;

namespace GahyeonCon.Interactables
{
    /// <summary>
    /// Hallway obstacle (crates/barricade) that can be destroyed by shooting it.
    /// </summary>
    public class DestructibleObstacle : MonoBehaviour, IShootable
    {
        [SerializeField] private int maxHp = 3;
        [SerializeField] private int destroyBonus = 150;

        private int _hp;
        private bool _destroyed;
        private Vector3 _basePos;
        private Coroutine _shakeRoutine;

        private void Awake()
        {
            _hp = maxHp;
            _basePos = transform.position;
        }

        public void OnShot(Vector3 hitPoint, Vector3 hitNormal)
        {
            if (_destroyed) return;

            _hp--;
            if (GameManager.Instance != null)
            {
                GameManager.Instance.PlaySfx(ProceduralAudioLibrary.DoorKnock, 0.7f, 1.35f);
            }

            if (_hp <= 0)
            {
                BreakApart(awardPoints: true);
            }
            else
            {
                if (_shakeRoutine != null) StopCoroutine(_shakeRoutine);
                _shakeRoutine = StartCoroutine(HitShake());
            }
        }

        public void ForceBreakByProfessor()
        {
            if (_destroyed) return;
            BreakApart(awardPoints: false);
        }

        private void BreakApart(bool awardPoints)
        {
            _destroyed = true;
            if (GameManager.Instance != null)
            {
                if (awardPoints)
                {
                    GameManager.Instance.AddBonusScore(destroyBonus, "장애물 파괴!");
                }
                GameManager.Instance.PlaySfx(ProceduralAudioLibrary.CrateBreak, 0.9f);
            }
            SpawnDebris();
            Destroy(gameObject);
        }

        private IEnumerator HitShake()
        {
            transform.position = _basePos + Random.insideUnitSphere * 0.05f;
            yield return new WaitForSeconds(0.05f);
            transform.position = _basePos;
        }

        private void SpawnDebris()
        {
            for (int i = 0; i < 8; i++)
            {
                GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
                piece.transform.position = transform.position + Vector3.up * 0.4f + Random.insideUnitSphere * 0.35f;
                piece.transform.localScale = new Vector3(0.22f, 0.16f, 0.22f);
                Destroy(piece.GetComponent<Collider>());
                Rigidbody rb = piece.AddComponent<Rigidbody>();
                rb.AddForce((Random.insideUnitSphere + Vector3.up * 0.8f) * 5.0f, ForceMode.Impulse);
                Destroy(piece, 1.8f);
            }
        }
    }
}
