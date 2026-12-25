using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using GameHandler;
using UnityEngine;
using UnityEngine.Tilemaps;
using Random = UnityEngine.Random;

namespace Ghosts
{
    public enum GhostMode
    {
        Chase,
        Scatter,
        Frightened,
        Eaten,
        LeavingHouse
    }

    public abstract class GhostAiMovement : MonoBehaviour
    {
        // Movement speed variables
        public float runSpeed = 4f;
        public float frightenedSpeed = 1f;
        public float eatenSpeed = 20f;

        // Tilemap variables
        public Tilemap tilemap;

        // Ghost target variables
        [Header("Local Area References (Auto-resolved if null)")]
        [SerializeField] protected GameHandler.GameHandler gameHandler;
        [SerializeField] protected global::ScoreHandler.ScoreHandler scoreHandler;

        public GameObject chaseModeTarget;
        public GameObject scatterModeTarget;

        // Sprites variables
        public SpriteRenderer eyesSpriteRenderer;
        public Sprite[] eyesSpriteArray;
        public SpriteRenderer bodyRenderer;

        // Frightened visuals
        [Header("Frightened Visuals")]
        public Color frightenedColor = new Color(0.13f, 0.25f, 1f, 1f);
        public Color frightenedEyesColor = Color.white;
        public Material frightenedMaterial;

        private Material _defaultBodyMaterial;
        private Color _defaultBodyColor = Color.white;
        private Material _defaultEyesMaterial;
        private Color _defaultEyesColor = Color.white;
        private Material _runtimeFrightenedMaterial;
        private bool _hasCachedVisuals;

        // Ghost direction variables
        public Vector2 initDirection = Vector2.left / 2;
        private Vector2 _direction;
        public Vector2 CurrentDirection => _direction.sqrMagnitude > 0.001f ? _direction.normalized : Vector2.zero;

        // Ghost current mode
        public Vector2 NextTileDestination { get; set; }
        private GhostMode _ghostMode;
        public GhostMode CurrentMode => _ghostMode;
        private bool _hasChangedMode;

        // Components
        private Rigidbody2D _rigidbody2D;

        // Ghost home
        public bool isInGhostHouse;
        private bool _ghostHomeReached;
        public Transform[] enterHomeWayPoints;
        public Transform[] exitHomeWayPoints;
        private int _currentWayPointDestinationIndex;

        // Ghost spawn
        [Header("Spawn Settings (Local Coordinates)")]
        [SerializeField] private Vector3 _spawnLocalPoint;
        private bool _hasInitializedSpawn;

        // Body animator
        public Animator bodyAnimator;

        // Audio
        public AudioSource goHomeAudioSource;
        public AudioSource eatenAudioSource;

        // Scores
        public int[] scoreValues =
        {
            200, 400, 800, 1600
        };

        // Ghosts eaten variables
        private const float GhostPauseEatenTime = 0.6f;
        public GhostScoreDisplayer ghostScoreDisplayer;


        private void Awake()
        {
            _rigidbody2D = GetComponent<Rigidbody2D>();
            if (!_hasInitializedSpawn)
            {
                _spawnLocalPoint = transform.localPosition;
                _hasInitializedSpawn = true;
            }
            if (bodyAnimator == null) bodyAnimator = GetComponentInChildren<Animator>();
            CacheDefaultVisuals();
            ResolveDependencies();
        }

        private void OnDestroy()
        {
            if (_runtimeFrightenedMaterial != null)
            {
                Destroy(_runtimeFrightenedMaterial);
                _runtimeFrightenedMaterial = null;
            }
        }

        private void Start()
        {
            var pos = transform.position;

            // Get components
            if (_rigidbody2D == null) _rigidbody2D = GetComponent<Rigidbody2D>();
            if (bodyAnimator == null) bodyAnimator = GetComponentInChildren<Animator>();

            ResolveDependencies();

            if (!_hasInitializedSpawn)
            {
                _spawnLocalPoint = transform.localPosition;
                _hasInitializedSpawn = true;
            }

            // Set initial direction
            _direction = initDirection;
            NextTileDestination = (Vector2)pos + initDirection;

            // Set initial mode
            if (isInGhostHouse)
                _ghostMode = GhostMode.LeavingHouse;
            else
                _ghostMode = GhostMode.Scatter;
        }

        public virtual void ResolveDependencies(GameHandler.GameHandler gh = null, global::ScoreHandler.ScoreHandler sh = null)
        {
            if (gh != null) gameHandler = gh;
            if (sh != null) scoreHandler = sh;

            Transform areaRoot = PacManArea.FindAreaRoot(transform);
            Transform searchRoot = areaRoot != null ? areaRoot : (transform.parent != null ? transform.parent : transform);

            if (gameHandler == null)
            {
                gameHandler = searchRoot.GetComponentInChildren<GameHandler.GameHandler>(true) ??
                              GetComponentInParent<GameHandler.GameHandler>() ??
                              (transform.parent == null ? FindFirstObjectByType<GameHandler.GameHandler>(FindObjectsInactive.Include) : null);
            }

            if (scoreHandler == null)
            {
                scoreHandler = searchRoot.GetComponentInChildren<global::ScoreHandler.ScoreHandler>(true) ??
                               GetComponentInParent<global::ScoreHandler.ScoreHandler>() ??
                               (transform.parent == null ? FindFirstObjectByType<global::ScoreHandler.ScoreHandler>(FindObjectsInactive.Include) : null);
            }

            if (tilemap == null)
            {
                tilemap = searchRoot.GetComponentInChildren<Tilemap>(true) ??
                          (transform.parent == null ? FindFirstObjectByType<Tilemap>(FindObjectsInactive.Include) : null);
            }

            if (chaseModeTarget == null)
            {
                if (gameHandler != null && gameHandler.Player != null)
                {
                    chaseModeTarget = gameHandler.Player.gameObject;
                }
                else
                {
                    var player = searchRoot.GetComponentInChildren<Player.PlayerController>(true) ??
                                 (transform.parent == null ? FindFirstObjectByType<Player.PlayerController>(FindObjectsInactive.Include) : null);
                    if (player != null)
                        chaseModeTarget = player.gameObject;
                }
            }
        }

        private void FixedUpdate()
        {
            switch (_ghostMode)
            {
                case GhostMode.Scatter:
                    Scatter();
                    break;
                case GhostMode.Chase:
                    Chase();
                    break;
                case GhostMode.Frightened:
                    Frightened();
                    break;
                case GhostMode.Eaten:
                    Eaten();
                    break;
                case GhostMode.LeavingHouse:
                    LeavingHouse();
                    break;
                default:
                    // Debug.LogError("Invalid Ghost Mode at 'FixedUpdate'");
                    break;
            }
        }

        public void SetGhostMode(GhostMode ghostMode, bool forceChange = false)
        {
            if (_ghostMode is GhostMode.Eaten or GhostMode.LeavingHouse && forceChange is false)
                return; // If ghost is eaten or is leaving home, it can't change mode.

            // If ghost is leaving home, it offset the position to the next tile
            if (_ghostMode == GhostMode.LeavingHouse)
            {
                NextTileDestination = (Vector2)transform.position + initDirection;
                _direction = initDirection.normalized;
            }

            // Change mode
            _ghostMode = ghostMode;

            // Update ghost and music
            switch (_ghostMode)
            {
                case GhostMode.Scatter:
                case GhostMode.Chase:
                    RestoreNormalVisuals();
                    if (bodyRenderer != null) bodyRenderer.enabled = true;
                    if (eyesSpriteRenderer != null) eyesSpriteRenderer.enabled = true;
                    UpdateNormalMoveRunAnimation();
                    break;
                case GhostMode.Frightened:
                    ApplyFrightenedVisuals();
                    UpdateFrightenedAnimation();
                    if (MusicHandler.MusicHandler.Instance != null)
                        MusicHandler.MusicHandler.Instance.PlayPacmanChase();
                    break;
                case GhostMode.Eaten:
                    StartCoroutine(GhostEatenPause());
                    break;
                case GhostMode.LeavingHouse:
                    RestoreNormalVisuals();
                    if (bodyRenderer != null) bodyRenderer.enabled = true;
                    break;
                default:
                    // Debug.LogError("Invalid Ghost Mode at 'SetGhostMode'");
                    throw new ArgumentOutOfRangeException();
            }

            _hasChangedMode = true;
        }

        #region Ghost Modes

        protected virtual void Chase()
        {
            // Different depending on ghost
        }

        private void Scatter()
        {
            ChaseTarget(scatterModeTarget, runSpeed);
        }

        private void Frightened()
        {
            var position = (Vector2)transform.position;

            // Move ghost
            MoveGhost(position, frightenedSpeed);

            // Check if ghost reached next tile
            var isCentered = position == NextTileDestination;
            if (!isCentered)
                return;

            if (_hasChangedMode)
            {
                _direction *= -1;
                _hasChangedMode = false;
            }
            else
            {
                // Check where the ghost can go
                var possibleDirections = FindPossibleDirections();

                // if two or more possible directions then delete the opposite direction (preventing the ghost from going back)
                if (possibleDirections.Count > 1)
                    for (var i = 0; i < possibleDirections.Count; i++)
                        if (possibleDirections[i] == -_direction)
                            possibleDirections.RemoveAt(i);

                // Choose a random direction
                var randomDirection = possibleDirections[Random.Range(0, possibleDirections.Count)];

                // Set new direction
                _direction = randomDirection;
            }

            NextTileDestination = position + _direction;
        }

        private void Eaten()
        {
            if (!_ghostHomeReached)
            {
                ChaseTarget(enterHomeWayPoints[0].transform.position, eatenSpeed);
                if (Vector2.Distance(transform.position, enterHomeWayPoints[0].transform.position) <= 0.5f)
                    _ghostHomeReached = true;
            }
            else if (FollowPath(enterHomeWayPoints, ref _currentWayPointDestinationIndex, eatenSpeed))
            {
                goHomeAudioSource.Stop();
                _ghostHomeReached = false;
                SetGhostMode(GhostMode.LeavingHouse, true);
            }
        }

        private void LeavingHouse()
        {
            if (FollowPath(exitHomeWayPoints, ref _currentWayPointDestinationIndex, runSpeed))
                SetGhostMode(GhostMode.Scatter, true);
        }

        #endregion

        #region Chase target and Folllow Path Functions

        private bool FollowPath(Transform[] waypoints, ref int currentWaypoint, float speed)
        {
            if (transform.position != waypoints[currentWaypoint].position)
            {
                var p = Vector2.MoveTowards(transform.position,
                    waypoints[currentWaypoint].position,
                    speed * Time.deltaTime);
                _rigidbody2D.MovePosition(p);
            }
            else
            {
                currentWaypoint++;

                if (currentWaypoint >= waypoints.Length)
                {
                    _currentWayPointDestinationIndex = 0;
                    return true;
                }
                else if (_ghostMode == GhostMode.Eaten)
                {
                    UpdateFollowPathMoveEatenAnimation(enterHomeWayPoints, _currentWayPointDestinationIndex);
                }
                else if (_ghostMode == GhostMode.LeavingHouse)
                {
                    UpdateFollowPathMoveRunAnimation(exitHomeWayPoints, _currentWayPointDestinationIndex);
                }
            }

            return false;
        }

        protected void ChaseTarget(GameObject target, float speed)
        {
            ChaseTarget(target.transform.position, speed);
        }

        protected void ChaseTarget(Vector2 targetPos, float speed)
        {
            var position = (Vector2)transform.position;

            // Move ghost
            MoveGhost(position, speed);

            // Check if ghost reached next tile
            var isCentered = position == NextTileDestination;
            if (!isCentered)
                return;

            var possibleDirections = FindPossibleDirections();

            // if two or more possible directions then delete the opposite direction (preventing the ghost from going back)
            if (possibleDirections.Count > 1)
                possibleDirections.Where(direction => direction == -_direction).ToList()
                    .ForEach(direction => possibleDirections.Remove(direction));
            // for (var i = 0; i < possibleDirections.Count; i++)
            //     if (possibleDirections[i] == -_direction)
            //         possibleDirections.RemoveAt(i);

            // Calculate the shortest distance to the target
            CalculateNextTileDestination(possibleDirections, position, targetPos);

            // Update animation each tile
            switch (_ghostMode)
            {
                case GhostMode.Chase or GhostMode.Scatter:
                    UpdateNormalMoveRunAnimation();
                    break;
                case GhostMode.Eaten:
                    UpdateNormalMoveEatenAnimation();
                    break;
            }
        }

        #endregion

        #region Find possible directions and movement sub-functions

        private List<Vector2> FindPossibleDirections()
        {
            var up = Vector2.up;
            var down = Vector2.down;
            var left = Vector2.left;
            var right = Vector2.right;

            var possibleDirections = new List<Vector2>();
            if (!DetectWallsAndDoors(up))
                possibleDirections.Add(up);
            if (!DetectWallsAndDoors(down))
                possibleDirections.Add(down);
            if (!DetectWallsAndDoors(left))
                possibleDirections.Add(left);
            if (!DetectWallsAndDoors(right))
                possibleDirections.Add(right);

            return possibleDirections;
        }

        private void CalculateNextTileDestination(List<Vector2> possibleDirections, Vector2 position, Vector2 targetPos)
        {
            var shortestDistance = float.MaxValue;
            var shortestDirection = Vector2.zero;

            foreach (var direction in possibleDirections)
            {
                var distance = Vector2.Distance(targetPos, position + direction);

                if (!(distance < shortestDistance)) continue;

                shortestDistance = distance;
                shortestDirection = direction;
            }

            _direction = shortestDirection;
            NextTileDestination = position + _direction;
        }

        private void MoveGhost(Vector2 position, float speed)
        {
            var positionVector = Vector2.MoveTowards(position, NextTileDestination, speed * Time.deltaTime);
            _rigidbody2D.MovePosition(positionVector);
        }

        private bool DetectWallsAndDoors(Vector2 dir)
        {
            var pos = (Vector2)transform.position;
            var cellPosition = tilemap.WorldToCell(pos + dir);
            var linecast = Physics2D.LinecastAll(pos + dir, pos);
            return linecast.Any(t => t.collider.CompareTag(tilemap.tag)) || tilemap.HasTile(cellPosition);
        }

        #endregion

        #region Animations functions

        private void CacheDefaultVisuals()
        {
            if (_hasCachedVisuals)
                return;

            if (bodyRenderer != null)
            {
                _defaultBodyMaterial = bodyRenderer.sharedMaterial;
                _defaultBodyColor = bodyRenderer.color;
            }

            if (eyesSpriteRenderer != null)
            {
                _defaultEyesMaterial = eyesSpriteRenderer.sharedMaterial;
                _defaultEyesColor = eyesSpriteRenderer.color;
            }

            _hasCachedVisuals = true;
        }

        private Material GetFrightenedMaterial()
        {
            if (frightenedMaterial != null)
                return frightenedMaterial;

            if (_runtimeFrightenedMaterial == null)
            {
                Shader solidColorShader = Shader.Find("Custom/SpriteSolidColor");
                if (solidColorShader != null)
                {
                    _runtimeFrightenedMaterial = new Material(solidColorShader);
                }
            }

            return _runtimeFrightenedMaterial;
        }

        private void ApplyFrightenedVisuals()
        {
            CacheDefaultVisuals();
            Material mat = GetFrightenedMaterial();

            if (bodyRenderer != null)
            {
                if (mat != null)
                    bodyRenderer.sharedMaterial = mat;
                bodyRenderer.color = frightenedColor;
            }

            if (eyesSpriteRenderer != null)
            {
                if (mat != null)
                    eyesSpriteRenderer.sharedMaterial = mat;
                eyesSpriteRenderer.color = frightenedEyesColor;
            }
        }

        private void RestoreNormalVisuals()
        {
            if (!_hasCachedVisuals)
                return;

            if (bodyRenderer != null)
            {
                bodyRenderer.sharedMaterial = _defaultBodyMaterial;
                bodyRenderer.color = _defaultBodyColor;
            }

            if (eyesSpriteRenderer != null)
            {
                eyesSpriteRenderer.sharedMaterial = _defaultEyesMaterial;
                eyesSpriteRenderer.color = _defaultEyesColor;
            }
        }

        private void UpdateFrightenedAnimation()
        {
            eyesSpriteRenderer.sprite = eyesSpriteArray[4];
        }

        private void UpdateNormalMoveRunAnimation()
        {
            ChangeRunAnimationSprites(_direction);
        }

        private void UpdateNormalMoveEatenAnimation()
        {
            ChangeEatenAnimationSprites(_direction);
        }

        private void UpdateFollowPathMoveRunAnimation(Transform[] waypoints, int currentWaypoint)
        {
            Vector2 dir = waypoints[currentWaypoint].position - transform.position;
            ChangeRunAnimationSprites(dir);
        }

        private void UpdateFollowPathMoveEatenAnimation(Transform[] waypoints, int currentWaypoint)
        {
            Vector2 dir = waypoints[currentWaypoint].position - transform.position;
            ChangeEatenAnimationSprites(dir);
        }

        private void ChangeRunAnimationSprites(Vector2 dir)
        {
            eyesSpriteRenderer.sprite = dir.y switch
            {
                > 0 => eyesSpriteArray[2],
                < 0 => eyesSpriteArray[3],
                _ => dir.x switch
                {
                    > 0 => eyesSpriteArray[0],
                    < 0 => eyesSpriteArray[1],
                    _ => eyesSpriteRenderer.sprite
                }
            };
        }

        private void ChangeEatenAnimationSprites(Vector2 dir)
        {
            eyesSpriteRenderer.sprite = dir.y switch
            {
                > 0 => eyesSpriteArray[7],
                < 0 => eyesSpriteArray[8],
                _ => dir.x switch
                {
                    > 0 => eyesSpriteArray[5],
                    < 0 => eyesSpriteArray[6],
                    _ => eyesSpriteRenderer.sprite
                }
            };
        }

        #endregion

        #region audio

        private void PlayEatenAudio()
        {
            if (eatenAudioSource.isPlaying)
                return;
            eatenAudioSource.Play();
        }

        private void PlayGoHomeAudio()
        {
            if (goHomeAudioSource.isPlaying)
                return;
            goHomeAudioSource.PlayScheduled(1f);
        }

        #endregion


        #region On trigger functions

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (other.CompareTag(TagsConstants.PlayerTag))
            {
                if (_ghostMode is GhostMode.Frightened or GhostMode.Eaten)
                {
                    SetGhostMode(GhostMode.Eaten);
                }
                else
                {
                    if (gameHandler == null) ResolveDependencies();
                    var gh = gameHandler != null ? gameHandler : GameHandler.GameHandler.Instance;
                    if (gh != null)
                        gh.KillPlayer();
                }
            }
        }

        private IEnumerator GhostEatenPause()
        {
            eyesSpriteRenderer.enabled = false;
            bodyRenderer.enabled = false;
            if (ghostScoreDisplayer != null)
                ghostScoreDisplayer.DisplayGhostScore();

            var gh = gameHandler != null ? gameHandler : GameHandler.GameHandler.Instance;
            var sh = scoreHandler != null ? scoreHandler : global::ScoreHandler.ScoreHandler.Instance;

            var scoreIndex = Mathf.Clamp(
                gh != null ? gh.GhostCountEaten++ : 0,
                0,
                scoreValues.Length - 1);

            if (sh != null)
                sh.AddScore(scoreValues[scoreIndex]);

            if (gh != null)
                gh.NotifyGhostEaten(scoreValues[scoreIndex]);

            PlayEatenAudio();

            // In RL: Remove 0.6s wait timer (WaitForSecondsRealtime). Transition immediately in 0.0s.
            if (ghostScoreDisplayer != null)
                ghostScoreDisplayer.HideGhostScore();

            RestoreNormalVisuals();
            UpdateNormalMoveEatenAnimation();
            eyesSpriteRenderer.enabled = true;
            PlayGoHomeAudio();
            yield break;
        }

        #endregion

        public void Reset()
        {
            transform.localPosition = _spawnLocalPoint;
            if (_rigidbody2D != null)
            {
                _rigidbody2D.linearVelocity = Vector2.zero;
                _rigidbody2D.position = transform.position;
            }

            _direction = initDirection.normalized;
            NextTileDestination = (Vector2)transform.position + initDirection;

            if (isInGhostHouse)
                _ghostMode = GhostMode.LeavingHouse;
            else
                _ghostMode = GhostMode.Scatter;

            _hasChangedMode = false;
            _currentWayPointDestinationIndex = 0;
            _ghostHomeReached = false;

            RestoreNormalVisuals();
            if (bodyRenderer != null) bodyRenderer.enabled = true;
            if (eyesSpriteRenderer != null) eyesSpriteRenderer.enabled = true;
            if (bodyAnimator != null) bodyAnimator.enabled = true;

            if (goHomeAudioSource != null && goHomeAudioSource.isPlaying) goHomeAudioSource.Stop();
            if (eatenAudioSource != null && eatenAudioSource.isPlaying) eatenAudioSource.Stop();

            UpdateNormalMoveRunAnimation();
        }
    }
}
