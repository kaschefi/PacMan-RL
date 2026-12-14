using System;
using GameHandler;
using Ghosts;
using Unity.MLAgents.Sensors;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace Player
{
    /// <summary>
    /// Zero-physics multi-scale 2D grid sensor centered on Pac-Man ("fovea + peripheral").
    /// Produces a (gridSize x gridSize x 8) tensor for CNN processing:
    ///   Channels 0-4 (Local 1x1 tiles/cell, +/-7 tiles):
    ///     0: Walls
    ///     1: Active standard pellets
    ///     2: Active energizers (power pellets)
    ///     3: Dangerous ghosts (Chase / Scatter)
    ///     4: Frightened ghosts (Edible)
    ///   Channels 5-7 (Peripheral 3x3 tiles/cell, +/-22 tiles = full maze):
    ///     5: Any active standard pellet in 3x3 patch
    ///     6: Any active energizer in 3x3 patch
    ///     7: Any dangerous ghost in 3x3 patch
    /// </summary>
    public class PacmanGridSensorComponent : SensorComponent
    {
        [Tooltip("Width and height of the local square grid centered on Pac-Man (must be odd).")]
        public int gridSize = 15;

        [Tooltip("Name reported to ML-Agents.")]
        public string sensorName = "PacmanGridSensor";

        [Header("Debug Visualization (Editor / Inference Only)")]
        [Tooltip("Draw live 15x15 Local Fovea and Peripheral vision minimaps in the Game View.")]
        public bool showDebugOverlay = true;

        [Tooltip("Display size in screen pixels for each 15x15 minimap.")]
        public int overlayPixelSize = 280;

        [Tooltip("Top-left screen position of the debug overlay.")]
        public Vector2 overlayOffset = new Vector2(16f, 16f);

        private PacmanGridSensor _sensor;
        private Texture2D _localTex;
        private Texture2D _peripheralTex;
        private GUIStyle _headerStyle;
        private GUIStyle _legendStyle;

        public override ISensor[] CreateSensors()
        {
            int size = Mathf.Max(3, gridSize | 1); // ensure odd >= 3
            _sensor = new PacmanGridSensor(transform, size, sensorName);
            return new ISensor[] { _sensor };
        }

        private void OnDestroy()
        {
            if (_localTex != null) Destroy(_localTex);
            if (_peripheralTex != null) Destroy(_peripheralTex);
        }

        private void EnsureDebugTextures(int size)
        {
            if (_localTex == null || _localTex.width != size)
            {
                if (_localTex != null) Destroy(_localTex);
                _localTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }

            if (_peripheralTex == null || _peripheralTex.width != size)
            {
                if (_peripheralTex != null) Destroy(_peripheralTex);
                _peripheralTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }
        }

        private void LateUpdate()
        {
            if (!showDebugOverlay || Application.isBatchMode || _sensor == null)
                return;

            _sensor.RefreshBuffer();

            int size = _sensor.GridSize;
            int half = size / 2;
            EnsureDebugTextures(size);

            Color bgLocal = new Color(0.07f, 0.07f, 0.11f, 1f);
            Color bgPeriph = new Color(0.06f, 0.08f, 0.10f, 1f);
            Color cWall = new Color(0.15f, 0.30f, 0.85f, 1f);
            Color cPellet = new Color(0.95f, 0.85f, 0.45f, 1f);
            Color cEnergizer = new Color(1.00f, 0.55f, 0.10f, 1f);
            Color cDanger = new Color(1.00f, 0.18f, 0.18f, 1f);
            Color cFrightened = new Color(0.10f, 0.90f, 1.00f, 1f);
            Color cPacman = new Color(1.00f, 0.95f, 0.00f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Local Fovea (Channels 0-4)
                    Color localCol = bgLocal;
                    if (_sensor.GetCell(y, x, 0) > 0.5f) localCol = cWall;
                    if (_sensor.GetCell(y, x, 1) > 0.5f) localCol = cPellet;
                    if (_sensor.GetCell(y, x, 2) > 0.5f) localCol = cEnergizer;
                    if (_sensor.GetCell(y, x, 4) > 0.5f) localCol = cFrightened;
                    if (_sensor.GetCell(y, x, 3) > 0.5f) localCol = cDanger;
                    if (x == half && y == half) localCol = cPacman;
                    _localTex.SetPixel(x, y, localCol);

                    // Peripheral Vision (Channels 5-7)
                    Color periphCol = bgPeriph;
                    if (_sensor.GetCell(y, x, 5) > 0.5f) periphCol = cPellet;
                    if (_sensor.GetCell(y, x, 6) > 0.5f) periphCol = cEnergizer;
                    if (_sensor.GetCell(y, x, 7) > 0.5f) periphCol = cDanger;
                    if (x == half && y == half) periphCol = cPacman;
                    _peripheralTex.SetPixel(x, y, periphCol);
                }
            }

            _localTex.Apply(false);
            _peripheralTex.Apply(false);
        }

        private void OnGUI()
        {
            if (!showDebugOverlay || Application.isBatchMode || _sensor == null || _localTex == null || _peripheralTex == null)
                return;

            int size = _sensor.GridSize;

            if (_headerStyle == null)
            {
                _headerStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 16,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                _headerStyle.normal.textColor = Color.white;
            }

            if (_legendStyle == null)
            {
                _legendStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    alignment = TextAnchor.MiddleCenter
                };
                _legendStyle.normal.textColor = new Color(0.88f, 0.88f, 0.88f, 1f);
            }

            float pad = 14f;
            float gap = 16f;
            float mapSize = Mathf.Max(75, overlayPixelSize);
            float panelW = pad * 2f + mapSize * 2f + gap;
            float panelH = pad * 2f + 26f + mapSize + 26f;

            Rect panelRect = new Rect(overlayOffset.x, overlayOffset.y, panelW, panelH);
            GUI.Box(panelRect, GUIContent.none);

            float leftX = overlayOffset.x + pad;
            float rightX = leftX + mapSize + gap;
            float titleY = overlayOffset.y + pad;
            float mapY = titleY + 24f;

            GUI.Label(new Rect(leftX, titleY, mapSize, 22f), $"Local Fovea ({size}x{size})", _headerStyle);
            GUI.Label(new Rect(rightX, titleY, mapSize, 22f), $"Peripheral ({size * 3}x{size * 3})", _headerStyle);

            GUI.DrawTexture(new Rect(leftX, mapY, mapSize, mapSize), _localTex, ScaleMode.StretchToFill, false);
            GUI.DrawTexture(new Rect(rightX, mapY, mapSize, mapSize), _peripheralTex, ScaleMode.StretchToFill, false);

            GUI.Label(
                new Rect(leftX, mapY + mapSize + 6f, mapSize * 2f + gap, 20f),
                "Blue:Wall  Yellow:Pellet  Orange:Energizer  Red:Ghost  Cyan:Frightened",
                _legendStyle
            );
        }

        private void OnDrawGizmos()
        {
            if (!showDebugOverlay || !gameObject.activeInHierarchy) return;
            int size = Mathf.Max(3, gridSize | 1);
            Gizmos.color = new Color(1f, 0.92f, 0.016f, 0.6f);
            Gizmos.DrawWireCube(transform.position, new Vector3(size, size, 0f));
        }
    }

    public class PacmanGridSensor : ISensor
    {
        private const int NumChannels = 8;

        private readonly Transform _agentTransform;
        private readonly int _gridSize;
        private readonly int _halfSize;
        private readonly string _name;
        private readonly ObservationSpec _observationSpec;
        private readonly float[] _buffer;

        private PlayerController _playerController;
        private PacManArea _pacManArea;
        private GameHandler.GameHandler _gameHandler;

        // Cached static maze data (walls and collectible cell coordinates never move)
        private bool _cacheInitialized;
        private BoundsInt _wallBounds;
        private bool[] _wallGrid;
        private Vector3Int[] _pelletCells;
        private Vector3Int[] _powerCells;

        public PacmanGridSensor(Transform agentTransform, int gridSize, string name)
        {
            _agentTransform = agentTransform;
            _gridSize = gridSize;
            _halfSize = gridSize / 2;
            _name = name;
            _observationSpec = ObservationSpec.Visual(NumChannels, gridSize, gridSize);
            _buffer = new float[gridSize * gridSize * NumChannels];
        }

        private void EnsureReferences()
        {
            if (_agentTransform == null) return;

            if (_playerController == null)
                _playerController = _agentTransform.GetComponent<PlayerController>();

            if (_pacManArea == null || _gameHandler == null)
            {
                Transform areaRoot = PacManArea.FindAreaRoot(_agentTransform);
                Transform searchRoot = areaRoot != null
                    ? areaRoot
                    : (_agentTransform.parent != null ? _agentTransform.parent : _agentTransform);

                if (_pacManArea == null)
                    _pacManArea = searchRoot.GetComponent<PacManArea>() ??
                                  searchRoot.GetComponentInChildren<PacManArea>(true);

                if (_gameHandler == null)
                    _gameHandler = searchRoot.GetComponentInChildren<GameHandler.GameHandler>(true) ??
                                   _agentTransform.GetComponentInParent<GameHandler.GameHandler>();
            }
        }

        public ObservationSpec GetObservationSpec() => _observationSpec;

        public CompressionSpec GetCompressionSpec() => CompressionSpec.Default();

        public byte[] GetCompressedObservation() => null;

        public string GetName() => _name;

        public void Update() { }

        public void Reset() { }

        private void InitializeStaticCache(Tilemap tilemap)
        {
            if (_cacheInitialized || tilemap == null) return;

            tilemap.CompressBounds();
            _wallBounds = tilemap.cellBounds;
            int w = _wallBounds.size.x;
            int h = _wallBounds.size.y;
            _wallGrid = new bool[w * h];

            for (int y = 0; y < h; y++)
            {
                int cy = _wallBounds.yMin + y;
                int rowOffset = y * w;
                for (int x = 0; x < w; x++)
                {
                    int cx = _wallBounds.xMin + x;
                    _wallGrid[rowOffset + x] = tilemap.HasTile(new Vector3Int(cx, cy, _wallBounds.zMin));
                }
            }

            if (_gameHandler != null)
            {
                if (_gameHandler.AllPacGums != null)
                {
                    var pellets = _gameHandler.AllPacGums;
                    _pelletCells = new Vector3Int[pellets.Length];
                    for (int i = 0; i < pellets.Length; i++)
                    {
                        if (pellets[i] != null)
                            _pelletCells[i] = tilemap.WorldToCell(pellets[i].transform.position);
                    }
                }

                if (_gameHandler.AllPowerPellets != null)
                {
                    var powers = _gameHandler.AllPowerPellets;
                    _powerCells = new Vector3Int[powers.Length];
                    for (int i = 0; i < powers.Length; i++)
                    {
                        if (powers[i] != null)
                            _powerCells[i] = tilemap.WorldToCell(powers[i].transform.position);
                    }
                }
            }

            _cacheInitialized = true;
        }

        private bool IsWallCached(int cx, int cy)
        {
            int lx = cx - _wallBounds.xMin;
            int ly = cy - _wallBounds.yMin;
            if (lx < 0 || lx >= _wallBounds.size.x || ly < 0 || ly >= _wallBounds.size.y)
                return false;
            return _wallGrid[ly * _wallBounds.size.x + lx];
        }

        public void RefreshBuffer()
        {
            Array.Clear(_buffer, 0, _buffer.Length);
            EnsureReferences();

            Tilemap tilemap = _playerController != null ? _playerController.tilemap : null;
            if (tilemap != null && _agentTransform != null)
            {
                if (!_cacheInitialized)
                    InitializeStaticCache(tilemap);

                Vector3Int centerCell = tilemap.WorldToCell(_agentTransform.position);

                // Channel 0: Walls (cached array lookup)
                for (int dy = -_halfSize; dy <= _halfSize; dy++)
                {
                    int gy = dy + _halfSize;
                    int cy = centerCell.y + dy;
                    for (int dx = -_halfSize; dx <= _halfSize; dx++)
                    {
                        if (IsWallCached(centerCell.x + dx, cy))
                        {
                            SetCell(gy, dx + _halfSize, 0, 1f);
                        }
                    }
                }

                // Channel 1 (Local) & Channel 5 (Peripheral): Active standard pellets
                if (_gameHandler != null && _gameHandler.AllPacGums != null && _pelletCells != null)
                {
                    var pellets = _gameHandler.AllPacGums;
                    for (int i = 0; i < pellets.Length; i++)
                    {
                        var pellet = pellets[i];
                        if (pellet != null && pellet.gameObject.activeSelf)
                        {
                            MarkCell(centerCell, _pelletCells[i], 1);
                            MarkPeripheralCell(centerCell, _pelletCells[i], 5);
                        }
                    }
                }

                // Channel 2 (Local) & Channel 6 (Peripheral): Active energizers
                if (_gameHandler != null && _gameHandler.AllPowerPellets != null && _powerCells != null)
                {
                    var powers = _gameHandler.AllPowerPellets;
                    for (int i = 0; i < powers.Length; i++)
                    {
                        var power = powers[i];
                        if (power != null && power.gameObject.activeSelf)
                        {
                            MarkCell(centerCell, _powerCells[i], 2);
                            MarkPeripheralCell(centerCell, _powerCells[i], 6);
                        }
                    }
                }

                // Channel 3 (Local Dangerous), Channel 4 (Local Frightened), Channel 7 (Peripheral Dangerous)
                GhostAiMovement[] ghosts = _pacManArea != null ? _pacManArea.Ghosts :
                    (_gameHandler != null ? _gameHandler.Ghosts : null);
                if (ghosts != null)
                {
                    for (int i = 0; i < ghosts.Length; i++)
                    {
                        var ghost = ghosts[i];
                        if (ghost == null || !ghost.gameObject.activeInHierarchy) continue;

                        GhostMode mode = ghost.CurrentMode;
                        if (mode == GhostMode.Chase || mode == GhostMode.Scatter)
                        {
                            Vector3Int ghostCell = tilemap.WorldToCell(ghost.transform.position);
                            MarkCell(centerCell, ghostCell, 3);
                            MarkPeripheralCell(centerCell, ghostCell, 7);
                        }
                        else if (mode == GhostMode.Frightened)
                        {
                            MarkWorldPos(tilemap, centerCell, ghost.transform.position, 4);
                        }
                    }
                }
            }
        }

        public int Write(ObservationWriter writer)
        {
            RefreshBuffer();

            // Write CHW tensor to ObservationWriter (matches ObservationSpec.Visual(channels, height, width))
            int idx = 0;
            for (int y = 0; y < _gridSize; y++)
            {
                for (int x = 0; x < _gridSize; x++)
                {
                    for (int c = 0; c < NumChannels; c++)
                    {
                        writer[c, y, x] = _buffer[idx++];
                    }
                }
            }

            return _buffer.Length;
        }

        private void MarkCell(Vector3Int centerCell, Vector3Int cell, int channel)
        {
            int dx = cell.x - centerCell.x;
            int dy = cell.y - centerCell.y;
            if (dx >= -_halfSize && dx <= _halfSize && dy >= -_halfSize && dy <= _halfSize)
            {
                SetCell(dy + _halfSize, dx + _halfSize, channel, 1f);
            }
        }

        private void MarkPeripheralCell(Vector3Int centerCell, Vector3Int cell, int channel)
        {
            int dx = cell.x - centerCell.x;
            int dy = cell.y - centerCell.y;
            // Symmetric 3x3 tiling centered on Pac-Man: [-1..1] -> 0, [2..4] -> +1, [-4..-2] -> -1, covering 45x45 tiles
            int px = Mathf.FloorToInt((dx + 1) / 3f);
            int py = Mathf.FloorToInt((dy + 1) / 3f);
            if (px >= -_halfSize && px <= _halfSize && py >= -_halfSize && py <= _halfSize)
            {
                SetCell(py + _halfSize, px + _halfSize, channel, 1f);
            }
        }

        private void MarkWorldPos(Tilemap tilemap, Vector3Int centerCell, Vector3 worldPos, int channel)
        {
            Vector3Int cell = tilemap.WorldToCell(worldPos);
            int dx = cell.x - centerCell.x;
            int dy = cell.y - centerCell.y;
            if (dx >= -_halfSize && dx <= _halfSize && dy >= -_halfSize && dy <= _halfSize)
            {
                SetCell(dy + _halfSize, dx + _halfSize, channel, 1f);
            }
        }

        private void SetCell(int y, int x, int channel, float value)
        {
            _buffer[(y * _gridSize + x) * NumChannels + channel] = value;
        }

        public int GridSize => _gridSize;

        public float GetCell(int y, int x, int channel)
        {
            return _buffer[(y * _gridSize + x) * NumChannels + channel];
        }
    }
}
