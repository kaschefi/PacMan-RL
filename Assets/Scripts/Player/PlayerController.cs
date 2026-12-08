using System;
using System.Linq;
using GameHandler;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Tilemaps;

namespace Player
{
    public class PlayerController : MonoBehaviour
    {
        // Player speed
        public float speed = 10f;

        // Animator
        public Animator animator;
        private static readonly int IsMoving = Animator.StringToHash(AnimationsConstants.PlayerIsMoving);

        // Rigidbody
        private Rigidbody2D _rigidbody2D;

        // Tilemap
        public Tilemap tilemap;

        // Init spawn position and direction
        public Vector2 initDirection = Vector2.left / 2;

        [Header("Spawn Settings (Local Coordinates)")]
        [SerializeField] private Vector3 _spawnLocalPosition;
        private bool _hasInitializedSpawn;

        // Player direction
        private Vector2 _lastInputDirection;
        private Vector2 _lastDirection;

        public Vector2 LastDirection => _lastDirection;
        public bool CanMoveDirection(Vector2 dir)
        {
            Vector2 pos = (Vector2)transform.position;
            Vector2 checkPos = Vector2.Distance(pos, NextDestination) <= 1.1f ? NextDestination : pos;
            return !DetectWallBorderAt(checkPos, dir);
        }

        // Sprite
        public SpriteRenderer spriteRenderer;


        public Vector2 NextDestination { get; set; }

        private void Awake()
        {
            _rigidbody2D = GetComponent<Rigidbody2D>();
            NextDestination = transform.position;
            if (!_hasInitializedSpawn)
            {
                _spawnLocalPosition = transform.localPosition;
                _hasInitializedSpawn = true;
            }
        }

        private void Start()
        {
            if (_rigidbody2D == null) _rigidbody2D = GetComponent<Rigidbody2D>();
            if (tilemap == null)
            {
                Transform areaRoot = PacManArea.FindAreaRoot(transform);
                Transform searchRoot = areaRoot != null ? areaRoot : (transform.parent != null ? transform.parent : transform);
                tilemap = searchRoot.GetComponentInChildren<Tilemap>(true) ?? (transform.parent == null ? FindFirstObjectByType<Tilemap>(FindObjectsInactive.Include) : null);
            }

            if (!_hasInitializedSpawn)
            {
                _spawnLocalPosition = transform.localPosition;
                _hasInitializedSpawn = true;
            }

            _lastDirection = initDirection.normalized;
            NextDestination = (Vector2)transform.position + _lastDirection / 2;
            RotateRenderer();
        }

        private void FixedUpdate()
        {
            var position = (Vector2)transform.position;

            // Evaluate tile-center turns BEFORE MovePosition so Pac-Man does not stall 1 physics step at every tile center
            if (Vector2.Distance(position, NextDestination) <= 0.001f)
            {
                position = NextDestination;
                transform.position = new Vector3(position.x, position.y, transform.position.z);

                // if is at the middle of a tile, has input and there is no wall in the direction of the input
                if (_lastInputDirection != Vector2.zero && !DetectWallBorderAt(position, _lastInputDirection))
                {
                    NextDestination = position + _lastInputDirection;
                    _lastDirection = _lastInputDirection;
                    if (animator != null) animator.SetBool(IsMoving, true);
                    RotateRenderer();
                }
                // if is at the middle of a tile and there is no wall in the current direction then continue in the same direction
                else if (_lastDirection != Vector2.zero && !DetectWallBorderAt(position, _lastDirection))
                {
                    NextDestination = position + _lastDirection;
                    if (animator != null) animator.SetBool(IsMoving, true);
                }
                else
                {
                    if (animator != null) animator.SetBool(IsMoving, false);
                }
            }

            if (Vector2.Distance(position, NextDestination) > 0.001f)
            {
                var positionVector = Vector2.MoveTowards(position, NextDestination, speed * Time.deltaTime);
                _rigidbody2D.MovePosition(positionVector);
            }
        }

        private void RotateRenderer()
        {
            if (spriteRenderer == null) return;
            var angle = Vector2.SignedAngle(Vector2.right, _lastDirection);
            spriteRenderer.transform.rotation = Quaternion.Euler(0, 0, angle);
        }

        private bool DetectWallBorder(Vector2 dir) => DetectWallBorderAt((Vector2)transform.position, dir);

        private bool DetectWallBorderAt(Vector2 pos, Vector2 dir)
        {
            if (tilemap == null) return false;
            // Detect a tile in the direction of the dir vector parameter
            var cellPosition = tilemap.WorldToCell(pos + dir);
            // Detect a door in the direction of the dir vector parameter using linecast
            var linecast = Physics2D.LinecastAll(pos + dir, pos);
            return linecast.Any(t => t.collider.CompareTag(tilemap.tag)) || tilemap.HasTile(cellPosition);
        }

        public void Reset()
        {
            transform.localPosition = _spawnLocalPosition;
            if (_rigidbody2D != null)
            {
                _rigidbody2D.linearVelocity = Vector2.zero;
                _rigidbody2D.position = transform.position;
            }

            NextDestination = (Vector2)transform.position + initDirection;
            _lastInputDirection = initDirection.normalized;
            _lastDirection = initDirection.normalized;
            RotateRenderer();

            if (animator != null)
            {
                animator.enabled = true;
                animator.SetBool(AnimationsConstants.PlayerIsMoving, false);
                animator.SetBool(AnimationsConstants.PlayerIsDead, false);
            }

            if (spriteRenderer != null)
                spriteRenderer.enabled = true;

            enabled = true;
        }

        public void Immobilize()
        {
            _lastInputDirection = Vector2.zero;
            _lastDirection = Vector2.zero;
            NextDestination = transform.position;
        }

        public void SetInputDirection(Vector2 direction)
        {
            if (direction != Vector2.zero) _lastInputDirection = direction;
        }
    }
}
