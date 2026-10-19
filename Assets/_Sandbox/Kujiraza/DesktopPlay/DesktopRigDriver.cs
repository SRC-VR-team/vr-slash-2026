#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace DesktopPlay
{
    // 入力とPointerより先に姿勢を確定し、OVRによる後続の更新はUpdatedAnchorsで補正する。
    [DefaultExecutionOrder(-200)]
    public sealed class DesktopRigDriver : MonoBehaviour
    {
        private const float SwingSeconds = 0.15f;
        private const float RecoverySeconds = 0.2f;
        // デスクトップでは体を寄せられないので、近くの標的へ剣を伸ばして振る。
        private const float AssistRange = 3f;
        private const float AssistConeDegrees = 50f;
        private const float HitMarkerSeconds = 0.2f;
        private static readonly Vector3[] AutoSwingDirections =
        {
            new Vector3(1f, -1f, 0f).normalized,
            new Vector3(-1f, -1f, 0f).normalized,
        };
        private OVRCameraRig _rig;
        private SwordWeapon _sword;
        private readonly Collider[] _assistBuffer = new Collider[32];
        private bool _hasAssistTarget;
        private Vector3 _assistLocalPoint;
        private int _autoSwingIndex;
        private float _hitMarkerUntil = float.NegativeInfinity;
        private bool _showDebug;
        private OVRManager _manager;
        private Camera _camera;
        private GunWeapon _gun;
        private FieldInfo _gunStatsField;
        private float _gunRange;
        private LineRenderer _gunBeam;
        private Transform _muzzle;
        private Color _beamColor;
        private Color _beamHitColor;
        private bool _enemyInRange;
        private Transform _rayOrigin;
        private SwordSwingDetector _detector;
        private Vector3 _swordHandPosition;
        private Quaternion _swordHandRotation;
        private Quaternion _rayHandRotation;
        private Quaternion _bladeHandRotation;
        private Vector3 _swingDirection = Vector3.down;
        private float _yaw;
        private float _pitch;
        private float _swingStartedAt = float.NegativeInfinity;
        private int _swingCount;
        private float _lastSpeed;
        private float _lastAlignment;
        private bool _ready;
        private int _uiMask;
        private int _damageableMask;
        private int _combatMask;
        private bool _showHelp = true;
        private CursorLockMode _previousCursorLock;
        private bool _previousCursorVisible;
        private bool _menuMode;

        public int SwingCount => _swingCount;

        private void OnEnable()
        {
            _rig = FindAnyObjectByType<OVRCameraRig>();
            if (_rig == null)
            {
                Debug.LogError("[DesktopPlay] MainのOVRCameraRigが見つかりません。", this);
                enabled = false;
                return;
            }

            _camera = _rig.centerEyeAnchor.GetComponent<Camera>();
            _manager = FindAnyObjectByType<OVRManager>();
            var player = _rig.GetComponentInParent<PlayerInput>();
            var pointer = player.GetComponentInChildren<VrPointer>(true);
            var pointerSettings = new SerializedObject(pointer);
            _rayOrigin = (Transform)RequiredProperty(pointerSettings, "_rayOrigin").objectReferenceValue;
            _uiMask = RequiredProperty(pointerSettings, "_mask").intValue;
            _gun = player.GetComponentInChildren<GunWeapon>(true);
            _gunStatsField = typeof(GunWeapon).GetField("_stats", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("[DesktopPlay] GunWeapon._stats が見つかりません。");
            var gunSettings = new SerializedObject(_gun);
            _damageableMask = RequiredProperty(gunSettings, "_damageableMask").intValue;
            _gunBeam = RequiredProperty(gunSettings, "_beam").objectReferenceValue as LineRenderer;
            _muzzle = RequiredProperty(gunSettings, "_muzzle").objectReferenceValue as Transform;
            _beamColor = RequiredProperty(gunSettings, "_beamColor").colorValue;
            _beamHitColor = RequiredProperty(gunSettings, "_beamHitColor").colorValue;
            _combatMask = _damageableMask | LayerMask.GetMask("Default", "Water");
            _detector = player.GetComponentInChildren<SwordSwingDetector>(true);
            _sword = player.GetComponentInChildren<SwordWeapon>(true);
            var follower = _detector.GetComponent<RightHandSwordFollower>();
            _swordHandPosition = follower != null ? follower.positionOffset
                : _rig.rightHandAnchor.InverseTransformPoint(_detector.transform.position);
            _swordHandRotation = follower != null ? Quaternion.Euler(follower.rotationOffset)
                : Quaternion.Inverse(_rig.rightHandAnchor.rotation) * _detector.transform.rotation;
            _rayHandRotation = Quaternion.Inverse(_rig.leftHandAnchor.rotation) * _rayOrigin.rotation;

            var settings = new SerializedObject(_detector);
            var edgeAxis = (SwordSwingDetector.EdgeAxis)RequiredProperty(settings, "_edgeAxis").enumValueIndex;
            Vector3 edge = edgeAxis == SwordSwingDetector.EdgeAxis.Up ? _detector.BladeTip.up
                : edgeAxis == SwordSwingDetector.EdgeAxis.Right ? _detector.BladeTip.right
                : _detector.BladeTip.forward;
            edge *= RequiredProperty(settings, "_edgeAxisSign").intValue < 0 ? -1f : 1f;
            Quaternion bladeFrame = Quaternion.LookRotation(
                _detector.transform.InverseTransformDirection(edge),
                _detector.transform.InverseTransformDirection(_detector.BladeTip.position - _detector.BladeRoot.position));
            _bladeHandRotation = _swordHandRotation * bladeFrame;
            _rig.UpdatedAnchors += ApplyPose;
            _detector.OnSwingStarted += OnSwingStarted;
            _detector.OnSwingTick += OnSwingTick;
            if (_sword != null)
                _sword.OnHitLanded += OnSwordHit;
            _previousCursorLock = Cursor.lockState;
            _previousCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            _ready = true;
            ApplyPose(_rig);
            Debug.Log($"[DesktopPlay] Ready. OVRManagerinitialized={OVRManager.OVRManagerinitialized}, "
                + $"XR active={UnityEngine.XR.XRSettings.isDeviceActive}, centerEye camera={_camera.enabled}", this);
        }

        private void OnDisable()
        {
            if (_rig != null)
                _rig.UpdatedAnchors -= ApplyPose;
            if (_detector != null)
            {
                _detector.OnSwingStarted -= OnSwingStarted;
                _detector.OnSwingTick -= OnSwingTick;
            }
            if (_sword != null)
                _sword.OnHitLanded -= OnSwordHit;
            if (_ready)
            {
                Cursor.lockState = _previousCursorLock;
                Cursor.visible = _previousCursorVisible;
            }
            _ready = false;
        }

        private void Update()
        {
            if (!_ready)
                return;

            if (Input.GetKeyDown(KeyCode.F1))
                _showHelp = !_showHelp;
            if (Input.GetKeyDown(KeyCode.F2))
                _showDebug = !_showDebug;
            // UIは画面に固定されるので、メニューの間はカーソルで指して選ぶ。
            bool menuMode = IsMenuPhase();
            if (menuMode != _menuMode)
            {
                _menuMode = menuMode;
                Cursor.lockState = menuMode ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = menuMode;
            }
            if (!menuMode && Input.GetKeyDown(KeyCode.Escape))
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            else if (!menuMode && (Input.GetKeyDown(KeyCode.Tab)
                || (Cursor.lockState != CursorLockMode.Locked && Input.GetMouseButtonDown(0))))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (!menuMode && Cursor.lockState == CursorLockMode.Locked)
            {
                _yaw += Input.GetAxisRaw("Mouse X") * 2f;
                _pitch = Mathf.Clamp(_pitch - Input.GetAxisRaw("Mouse Y") * 2f, -80f, 80f);
            }

            bool slash = Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.E);
            if (slash && Time.time - _swingStartedAt >= SwingSeconds + RecoverySeconds)
                StartSwing();
            ApplyPose(_rig);
            _gunRange = ((WeaponStats)_gunStatsField.GetValue(_gun)).Range;
            _enemyInRange = GameManager.Instance != null && GameManager.Instance.Phase == GamePhase.InStage
                && Physics.Raycast(_camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)),
                    _gunRange, _damageableMask, QueryTriggerInteraction.Collide);
        }

        // 狙いのビームはGunWeaponのUpdateで引かれるが、船（銃を含む）がその後のUpdateで進むと、
        // 起点が1フレーム分の移動だけ取り残され、視点を振るほど画面上で銃口から離れて見える。
        // 全Updateの後に、GunWeaponと同じRay・マスクで移動後の銃口から引き直す。
        private void LateUpdate()
        {
            if (!_ready || _gunBeam == null || !_gunBeam.enabled || _muzzle == null)
                return;
            Vector3 origin = _muzzle.position;
            Vector3 end = origin + _muzzle.forward * _gunRange;
            bool hitSomething = Physics.Raycast(new Ray(origin, _muzzle.forward), out RaycastHit hit, _gunRange, _damageableMask);
            if (hitSomething)
                end = hit.point;
            _gunBeam.positionCount = 2;
            _gunBeam.SetPosition(0, origin);
            _gunBeam.SetPosition(1, end);
            Color color = hitSomething ? _beamHitColor : _beamColor;
            _gunBeam.startColor = color;
            _gunBeam.endColor = color;
        }

        // WASDで方向を指定しなければ、右斜め・左斜めを交互に振る。
        private void StartSwing()
        {
            Vector3 direction = new Vector3(
                (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0),
                (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0), 0);
            if (direction.sqrMagnitude > 0f)
            {
                _swingDirection = direction.normalized;
            }
            else
            {
                _swingDirection = AutoSwingDirections[_autoSwingIndex];
                _autoSwingIndex = (_autoSwingIndex + 1) % AutoSwingDirections.Length;
            }
            _hasAssistTarget = FindAssistTarget(out _assistLocalPoint);
            _swingStartedAt = Time.time;
        }

        // 視線から AssistConeDegrees 以内・AssistRange 以内で、視線に最も近い標的を選ぶ。
        private bool FindAssistTarget(out Vector3 localPoint)
        {
            localPoint = default;
            Transform head = _rig.centerEyeAnchor;
            int count = Physics.OverlapSphereNonAlloc(head.position, AssistRange, _assistBuffer,
                _damageableMask, QueryTriggerInteraction.Collide);
            float bestAngle = AssistConeDegrees;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                Collider collider = _assistBuffer[i];
                if (PlayerRegistry.Player != null && collider.transform.IsChildOf(PlayerRegistry.Player))
                    continue;
                if (collider.GetComponentInParent<IDamageable>() == null)
                    continue;
                Vector3 center = collider.bounds.center;
                float angle = Vector3.Angle(head.forward, center - head.position);
                if (angle >= bestAngle)
                    continue;
                bestAngle = angle;
                localPoint = _rig.trackingSpace.InverseTransformPoint(center);
                found = true;
            }
            return found;
        }

        private void ApplyPose(OVRCameraRig rig)
        {
            if (!_ready)
                return;

            var space = rig.trackingSpace;
            Quaternion view = space.rotation * Quaternion.Euler(_pitch, _yaw, 0f);
            float headHeight = _manager != null && _manager.trackingOriginType != OVRManager.TrackingOrigin.EyeLevel
                ? 1.6f : 0f;
            Vector3 head = space.TransformPoint(new Vector3(0f, headHeight, 0f));
            rig.centerEyeAnchor.SetPositionAndRotation(head, view);
            rig.leftEyeAnchor.SetPositionAndRotation(head, view);
            rig.rightEyeAnchor.SetPositionAndRotation(head, view);

            Ray ray = _menuMode ? _camera.ScreenPointToRay(Input.mousePosition)
                : _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 point = AimPoint(ray);
            Vector3 left = head + view * new Vector3(-0.3f, -0.3f, 0.45f);
            AimGunAt(point, left, view * Vector3.up);

            float elapsed = Time.time - _swingStartedAt;
            float angle = elapsed < SwingSeconds
                ? Mathf.Lerp(-65f, 65f, Mathf.Clamp01(elapsed / SwingSeconds))
                : Mathf.Lerp(65f, -65f, Mathf.Clamp01((elapsed - SwingSeconds) / RecoverySeconds));
            Quaternion arc = Quaternion.AngleAxis(angle, Vector3.Cross(Vector3.forward, _swingDirection));
            // 標的があれば、振りの間だけ刃の中ほどが標的を通るよう手を伸ばし、振りの向きも標的へ向ける。
            Quaternion swingFrame = view;
            Vector3 handPosition = head + view * new Vector3(0.35f, -0.35f, 0.45f);
            if (_hasAssistTarget && elapsed < SwingSeconds + RecoverySeconds)
            {
                Vector3 toTarget = space.TransformPoint(_assistLocalPoint) - head;
                swingFrame = Quaternion.LookRotation(toTarget, space.up);
                Vector3 reach = head + swingFrame * new Vector3(0f, 0f,
                    Mathf.Clamp(toTarget.magnitude - 0.55f, 0.3f, AssistRange));
                float blend = elapsed < SwingSeconds ? 1f : 1f - Mathf.Clamp01((elapsed - SwingSeconds) / RecoverySeconds);
                swingFrame = Quaternion.Slerp(view, swingFrame, blend);
                handPosition = Vector3.Lerp(handPosition, reach, blend);
            }
            Quaternion hand = swingFrame * arc * Quaternion.LookRotation(_swingDirection, Vector3.forward)
                * Quaternion.Inverse(_bladeHandRotation);
            rig.rightHandAnchor.SetPositionAndRotation(handPosition, hand);

            // Follower付きの構成でも、同順序のLateUpdateに依存せず判定前に姿勢を確定する。
            _detector.transform.SetPositionAndRotation(
                rig.rightHandAnchor.TransformPoint(_swordHandPosition),
                hand * _swordHandRotation);
        }

        private void AimGunAt(Vector3 point, Vector3 handPosition, Vector3 up)
        {
            Vector3 offset = Quaternion.Inverse(_rayOrigin.rotation)
                * (_rayOrigin.position - _rig.leftHandAnchor.position);
            Vector3 direction = (point - handPosition).normalized;
            // 近いパネルが銃口より手前に来ないよう、必要な距離だけ手を引く。
            float distance = Mathf.Max(Vector3.Distance(point, handPosition), offset.magnitude + 0.1f);
            handPosition = point - direction * distance;
            // 手から対象へのベクトルは、銃口の横ずれと「銃口まで＋Rayの長さ」の合成になる。
            float forward = Mathf.Sqrt(distance * distance - offset.x * offset.x - offset.y * offset.y);
            Quaternion rotation = Quaternion.LookRotation(direction, up)
                * Quaternion.FromToRotation(new Vector3(offset.x, offset.y, forward), Vector3.forward);
            _rig.leftHandAnchor.SetPositionAndRotation(handPosition, rotation * Quaternion.Inverse(_rayHandRotation));
        }

        private Vector3 AimPoint(Ray ray)
        {
            bool ui = IsMenuPhase();
            Vector3 point = ray.GetPoint(100f);
            float nearest = 100f;
            foreach (var hit in Physics.RaycastAll(ray, nearest, ui ? _uiMask : _combatMask,
                ui ? QueryTriggerInteraction.UseGlobal : QueryTriggerInteraction.Collide))
            {
                if ((PlayerRegistry.Player != null && hit.collider.transform.IsChildOf(PlayerRegistry.Player))
                    || hit.distance >= nearest)
                    continue;
                // 視界追従HUD（脅威インジケーター等）は目の前にあるので、照準点にすると銃が内側へ大きく曲がる。
                if (!ui && (hit.collider.GetComponentInParent<HudPanelAnchor>() != null
                    || hit.collider.GetComponentInParent<HudFollower>() != null))
                    continue;
                if (!ui && hit.collider.isTrigger && (_damageableMask & (1 << hit.collider.gameObject.layer)) == 0)
                    continue;
                nearest = hit.distance;
                point = hit.point;
            }
            return point;
        }

        private static bool IsMenuPhase()
        {
            var phase = GameManager.Instance != null ? GameManager.Instance.Phase : GamePhase.Title;
            return phase == GamePhase.Title || phase == GamePhase.Intermission
                || phase == GamePhase.GameOver || phase == GamePhase.Passthrough;
        }

        private static SerializedProperty RequiredProperty(SerializedObject owner, string name)
        {
            var property = owner.FindProperty(name);
            if (property == null)
                throw new InvalidOperationException($"[DesktopPlay] {owner.targetObject.GetType().Name}.{name} "
                    + "が見つかりません。本番側のフィールド変更を確認してください。");
            return property;
        }

        private void OnSwingStarted(SwordSwing swing)
        {
            _swingCount++;
        }

        private void OnSwingTick(SwordSwing swing)
        {
            _lastSpeed = swing.TipVelocity.magnitude;
            _lastAlignment = swing.EdgeAlignmentCos;
        }

        private void OnSwordHit(SwordHit hit)
        {
            _hitMarkerUntil = Time.time + HitMarkerSeconds;
        }

        private void OnGUI()
        {
            Color previousColor = GUI.color;
            float cx = Screen.width * 0.5f;
            float cy = Screen.height * 0.5f;
            GUI.color = _enemyInRange ? Color.red : Color.white;
            if (!_menuMode)
            {
                GUI.DrawTexture(new Rect(cx - 6f, cy - 1f, 12f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(cx - 1f, cy - 6f, 2f, 12f), Texture2D.whiteTexture);
            }
            if (Time.time < _hitMarkerUntil)
            {
                // 剣が当たった合図。中心の四隅に小さな印を出す。
                GUI.color = Color.yellow;
                foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
                    GUI.DrawTexture(new Rect(cx + corner.x * 12f - 3f, cy + corner.y * 12f - 3f, 6f, 6f), Texture2D.whiteTexture);
            }
            GUI.color = previousColor;
            if (!_menuMode && Cursor.lockState != CursorLockMode.Locked)
                GUI.Label(new Rect(cx - 90f, cy + 24f, 180f, 22f), "Click to capture mouse", GUI.skin.box);
            if (!_showHelp)
                return;
            var gm = GameManager.Instance;
            // 上の隅はHP・スコアが使うので、ヘルプは左下に出す。
            float helpHeight = _showDebug ? 220 : 154;
            GUILayout.BeginArea(new Rect(12, Screen.height - helpHeight - 12, 470, helpHeight), GUI.skin.box);
            GUILayout.Label("Mouse: Look    Left click: Gun    Right hold: Charge");
            GUILayout.Label("Menu: point with the mouse cursor and left click");
            GUILayout.Label("Space / E: Slash (reaches nearby enemy)    +WASD: slash direction");
            GUILayout.Label($"Crosshair red = gun in range ({_gunRange:0.#}m)    Yellow marks = sword hit");
            GUILayout.Label("Esc: free mouse    F1: hide help    F2: debug");
            if (_showDebug)
            {
                GUILayout.Label($"Phase: {(gm != null ? gm.Phase.ToString() : "Loading")}  Stage: {gm?.StageId}  HP: {gm?.Hp:0}/{gm?.MaxHp:0}");
                GUILayout.Label($"Swing: {_detector != null && _detector.IsSwinging}  Count: {_swingCount}  Last: {_lastSpeed:0.0} m/s  cos: {_lastAlignment:0.00}");
                GUILayout.Label($"OVRManagerinitialized: {OVRManager.OVRManagerinitialized}  XR active: {UnityEngine.XR.XRSettings.isDeviceActive}");
            }
            GUILayout.EndArea();
        }
    }
}
#endif
