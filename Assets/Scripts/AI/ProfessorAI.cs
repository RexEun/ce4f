using UnityEngine;
using UnityEngine.AI;
using GahyeonCon.Core;
using GahyeonCon.Player;

namespace GahyeonCon.AI
{
    /// <summary>
    /// Chases the player through the department hallway at a speed scaled by total knock count.
    /// </summary>
    public class ProfessorAI : MonoBehaviour
    {
        [SerializeField] private string professorName = "K 교수님";
        [SerializeField] private float catchDistance = 1.4f;
        [SerializeField] private float speedMultiplier = 1.0f;
        [SerializeField] private bool sealsPlayerSprint = false;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Vector3 doorwayExitPoint;
        [SerializeField] private bool hasDoorwayExit;

        private NavMeshAgent _agent;
        private Transform _playerTarget;
        private bool _isChasing;
        private bool _exitedRoom;
        private Vector3 _visualBaseLocalPos;

        private void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            if (visualRoot != null)
            {
                _visualBaseLocalPos = visualRoot.localPosition;
            }
        }

        public void Configure(string profName, Transform visual, Vector3 exitPoint, float speedMult = 1.0f, bool sealSprint = false)
        {
            professorName = profName;
            visualRoot = visual;
            doorwayExitPoint = exitPoint;
            hasDoorwayExit = true;
            speedMultiplier = speedMult;
            sealsPlayerSprint = sealSprint;
            if (visualRoot != null)
            {
                _visualBaseLocalPos = visualRoot.localPosition;
            }
        }

        private void Start()
        {
            PlayerRigController player = FindFirstObjectByType<PlayerRigController>();
            if (player != null)
            {
                _playerTarget = player.transform;
            }
            if (_agent != null)
            {
                _agent.enabled = false;
            }
        }

        public void ActivateChase()
        {
            _isChasing = true;
            _exitedRoom = !hasDoorwayExit;
            if (sealsPlayerSprint && GameManager.Instance != null)
            {
                GameManager.Instance.SealPlayerSprint();
            }
            if (_agent != null)
            {
                _agent.enabled = _exitedRoom;
            }
        }

        private void Update()
        {
            if (!_isChasing || _playerTarget == null) return;
            if (GameManager.Instance == null || GameManager.Instance.CurrentState != GameState.Playing)
            {
                if (_agent != null && _agent.enabled) _agent.isStopped = true;
                return;
            }

            float currentSpeed = GameManager.Instance.GetProfessorSpeed() * speedMultiplier;

            // Step 1: Exit cleanly through the center of the doorway into the hallway first
            if (!_exitedRoom && hasDoorwayExit)
            {
                Vector3 toExit = doorwayExitPoint - transform.position;
                toExit.y = 0f;
                if (toExit.magnitude > 0.25f)
                {
                    Vector3 dir = toExit.normalized;
                    transform.position += dir * (currentSpeed * Time.deltaTime);
                    transform.rotation = Quaternion.LookRotation(dir);
                    AnimateWalk(currentSpeed);
            SmashNearbyObstacles();
                    return;
                }
                else
                {
                    _exitedRoom = true;
                    if (_agent != null)
                    {
                        _agent.enabled = true;
                        _agent.Warp(transform.position);
                    }
                }
            }

            bool movedWithNavMesh = false;

            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = false;
                _agent.speed = currentSpeed;
                _agent.SetDestination(_playerTarget.position);

                if (_agent.pathStatus == NavMeshPathStatus.PathComplete && !_agent.pathPending)
                {
                    movedWithNavMesh = true;
                }
            }

            if (!movedWithNavMesh)
            {
                // Direct steering fallback if NavMesh path is incomplete or blocked
                if (_agent != null && _agent.enabled) _agent.isStopped = true;
                Vector3 dir = _playerTarget.position - transform.position;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.01f)
                {
                    dir.Normalize();
                    transform.position += dir * (currentSpeed * Time.deltaTime);
                    transform.rotation = Quaternion.LookRotation(dir);
                }
            }

            AnimateWalk(currentSpeed);
            SmashNearbyObstacles();

            Vector3 flatPlayer = new Vector3(_playerTarget.position.x, 0f, _playerTarget.position.z);
            Vector3 flatSelf = new Vector3(transform.position.x, 0f, transform.position.z);
            float dist = Vector3.Distance(flatPlayer, flatSelf);
            GameManager.Instance.ReportChaserDistance(dist);
            if (dist <= catchDistance)
            {
                _isChasing = false;
                GameManager.Instance.TriggerGameOver(professorName);
            }
        }

        private void SmashNearbyObstacles()
        {
            Collider[] hits = Physics.OverlapSphere(transform.position + Vector3.up * 0.7f, 1.1f);
            foreach (var h in hits)
            {
                var obs = h.GetComponentInParent<GahyeonCon.Interactables.DestructibleObstacle>();
                if (obs != null)
                {
                    obs.ForceBreakByProfessor();
                }
            }
        }

        private void AnimateWalk(float currentSpeed)
        {
            if (visualRoot != null)
            {
                float bob = Mathf.Abs(Mathf.Sin(Time.time * currentSpeed * 2.4f)) * 0.12f;
                visualRoot.localPosition = _visualBaseLocalPos + Vector3.up * bob;
            }
        }
    }
}
