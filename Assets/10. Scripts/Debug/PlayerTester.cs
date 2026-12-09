using Study.Utilities;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PROJECT3D
{
    // 테스트용 키 입력 (플레이어 생성은 PlayerSpawner로 옮김)
    public class PlayerTester : CombatEntity
    {
        [Header("참조 설정")]
        [SerializeField] private CharacterController3D movement;         // 이동 / 점프 / 중력
        [SerializeField] private CameraController      cameraController; // 마우스 카메라 회전
        
        public float moveSpeed = 5f;
        
        #region UnityMethod

        private void Awake()
        {
            movement = GetComponent<CharacterController3D>();
            cameraController = GetComponentInChildren<CameraController>();
        }
        
        private void Update()
        {
            UpdateMovement();
            UpdateCameraRotate();
        }
        
        private void UpdateMovement()
        {
            Vector2 inputAxis = SimpleInput.GetMoveAxisRaw();
            movement.SetValue(inputAxis, moveSpeed, cameraController.YawRotation);
            if (SimpleInput.GetKeyDown(Key.Space)) movement.RequestJump();
        }
        
        private void UpdateCameraRotate()
        {
            Vector2 delta = SimpleInput.GetMouseDelta();
            if (delta.sqrMagnitude < 1) return;
            cameraController.SetMouseDelta(delta);
        }

        #endregion

        public override void TakeDamage(CombatEvent combatEvent)
        {
            
        }

        public override void TakeHeal(HealEvent healEvent)
        {
            
        }
    }
}