using UnityEngine;

namespace PROJECT3D
{
    // 상호작용 방식
    public enum InteractMode
    {
        Hold, // 범위 안에서 F키를 누르고 있으면 게이지가 찬다 (떼면 0)
        Zone, // 범위 안에 머물러 있으면 게이지가 찬다 (나가면 천천히 줄어든다)
    }
    
    public interface IInteractable
    {
        Vector3 Position { get; }          // 범위 판정 기준 위치
        InteractMode InteractMode { get; } // Hold / Zone
        float InteractRange { get; }       // 상호작용 거리 (수평)
        float InteractTime { get; }        // 게이지가 다 차는 데 걸리는 시간(초)
        bool CanInteract { get; }          // 지금 상호작용 가능한지 (올라오는 중 / 이미 씀 = false)
        string DisplayName { get; }        // 게이지 UI에 보일 이름
        float Progress { get; set; }       // 게이지 0 ~ 1 (InteractionSystem이 채운다)

        // 게이지가 다 찼을 때 한 번 호출
        void Activate(Player player);
    }
}