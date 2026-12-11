// ===== 새로 추가 : 파일 전체 (부채꼴 범위표시) =====
using UnityEngine;

namespace PROJECT3D
{
    // 부채꼴 범위표시 (브레스). 셰이더 : PROJECT3D/SectorRangeIndicator
    //  - 셰이더가 꼭짓점 · 방향 · 반경 · 반각으로 부채꼴만 잘라서 그린다 (돌진 / 포격 범위표시와 같은 박스 투영)
    //  - [변경] 부채꼴 범위 = 부채꼴 × 줄기 모양 높이 범위 (SetBeamBand. 브레스 줄기 원뿔)
    //      꼭짓점에서 거리마다 높이 범위가 다르다 : 입 쪽(mouthDistance)은 입 높이 ± 시작 반경 → 끝(반경)은 끝 높이 ± 끝 반경
    //      바닥 높이가 그 거리의 높이 범위 안인 땅 · 장애물에만 그린다 (높거나 낮은 곳은 줄기가 닿지 않는 곳 → 비움)
    //  - [변경] 높이 범위 = 줄기 선 ± 줄기 반경 + 보스가 선 바닥 평면 ± 끝 절반 (둘 중 하나라도 안이면 그린다)
    //  - [변경] 보스 몸 기울기(경사)를 따른다 : 끝 높이 = 꼭짓점을 지나는 기울어진 바닥 평면 높이 (방향마다 다르다)
    //  - 상자는 꼭짓점 중심 (반경 × 2) 정사각형, 높이는 높이 범위 전체를 덮는다
    public class SectorRangeIndicator : RangeIndicator
    {
        [Header("높이")]
        [SerializeField] private float defaultHalfHeight = 4f; // [변경] SetBeamBand를 안 불렀을 때 높이 범위 (꼭짓점 높이 ± 이 값)

        // [변경] 줄기 모양 높이 범위 (SetBeamBand로 정한다)
        private bool  hasBand;
        private float bandMouthDistance; // 꼭짓점 → 입 수평 거리 (여기까지는 입 쪽 높이 범위 그대로)
        private float bandStartY;        // 입 쪽 높이 범위 중심 (입 높이)
        private float bandStartHalf;     // 입 쪽 높이 범위 절반
        private float bandEndY;          // 끝 높이 범위 중심
        private float bandEndHalf;       // 끝 높이 범위 절반
        private Vector2 bandTilt;        // 새로 추가 : 기울어진 바닥 평면의 기울기 (x · z로 1m 갈 때 높이 변화)

        private static readonly int OriginId    = Shader.PropertyToID("_Origin");
        private static readonly int ForwardId   = Shader.PropertyToID("_Forward");
        private static readonly int RadiusId    = Shader.PropertyToID("_Radius");
        private static readonly int HalfAngleId = Shader.PropertyToID("_HalfAngle");
        private static readonly int BandStartId = Shader.PropertyToID("_BandStart"); // 새로 추가 : x 입 거리 · y 입 쪽 중심 · z 입 쪽 절반
        private static readonly int BandEndId   = Shader.PropertyToID("_BandEnd");   // 새로 추가 : y 끝 중심 · z 끝 절반 · [변경] zw 대신 _BandTilt
        private static readonly int BandTiltId  = Shader.PropertyToID("_BandTilt");  // 새로 추가 : xy 기울어진 바닥 평면의 기울기

        #region 외부 설정

        // 새로 추가 : 줄기 모양 높이 범위. Show 전에 부른다 (패턴 시작마다)
        //  mouthDistance : 꼭짓점 → 입 수평 거리, startY / startHalf : 입 쪽 중심 · 절반, endY / endHalf : 끝(반경) 중심 · 절반
        //  tilt : 기울어진 바닥 평면의 기울기 (GetTilt로 몸 위쪽 방향에서 구한다)
        public void SetBeamBand(float mouthDistance, float startY, float startHalf, float endY, float endHalf, Vector2 tilt)
        {
            bandTilt = tilt; // 새로 추가
            hasBand = true;
            bandMouthDistance = Mathf.Max(mouthDistance, 0f);
            bandStartY = startY;
            bandStartHalf = Mathf.Max(startHalf, 0.01f);
            bandEndY = endY;
            bandEndHalf = Mathf.Max(endHalf, 0.01f);
        }

        // 새로 추가 : 몸 위쪽 방향(기울어진 바닥 법선) → 바닥 평면 기울기 (x · z로 1m 갈 때 높이 변화)
        public static Vector2 GetTilt(Vector3 up)
        {
            if (up.y < 0.1f) return Vector2.zero; // 거의 누움 (안 쓰는 경우)
            return new Vector2(-up.x / up.y, -up.z / up.y);
        }

        // 새로 추가 : 꼭짓점에서 수평 오프셋 offset(x, z)인 곳의 높이 범위 (셰이더 · 기즈모 · 불이 같은 계산)
        //  [변경] 끝 쪽일수록 기울어진 바닥 평면 높이를 더한다 (입 쪽은 실제 입 높이 그대로)
        public static void GetBandAt(Vector2 offset, float radius, float mouthDistance, float startY, float startHalf, float endY, float endHalf, Vector2 tilt, out float minY, out float maxY)
        {
            float distance = offset.magnitude;
            float t = Mathf.InverseLerp(mouthDistance, Mathf.Max(radius, mouthDistance + 0.01f), distance);
            float center = Mathf.Lerp(startY, endY, t) + Vector2.Dot(tilt, offset) * t; // [변경] + 기울기
            float half = Mathf.Lerp(startHalf, endHalf, t);
            // [변경] + 보스가 선 바닥 평면 ± 끝 절반 (거리 상관없이) : 줄기 선에서 조금 벗어난 옆 경사 · 보스 앞 바닥이 비던 것
            //  → 일반 경사는 다 들어가고, 정말 높은 절벽 · 깊은 낭떠러지만 빠진다
            float groundY = endY + Vector2.Dot(tilt, offset);
            minY = Mathf.Min(center - half, groundY - endHalf);
            maxY = Mathf.Max(center + half, groundY + endHalf);
        }

        // origin : 꼭짓점, forward : 가운데 방향(수평), radius : 반경, angle : 전체 각도(도), fill : 진행도 0 ~ 1
        // [변경] minY / maxY(부채꼴 안 바닥 높이 범위) 삭제 → 줄기 모양 높이 범위로 그린다
        public void Show(Vector3 origin, Vector3 forward, float radius, float angle, float fill)
        {
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f) return;
            forward.Normalize();
            radius = Mathf.Max(radius, 0.01f);

            float mouthDistance = hasBand ? bandMouthDistance : 0f;
            float startY = hasBand ? bandStartY : origin.y;
            float startHalf = hasBand ? bandStartHalf : defaultHalfHeight;
            float endY = hasBand ? bandEndY : origin.y;
            float endHalf = hasBand ? bandEndHalf : defaultHalfHeight;
            Vector2 tilt = hasBand ? bandTilt : Vector2.zero; // 새로 추가
            float tiltHeight = tilt.magnitude * radius;       // 새로 추가 : 끝에서 기울기로 오르내리는 최대 높이

            // 상자 : 높이 범위 전체를 덮는다 // [변경] + 기울기
            float bottom = Mathf.Min(startY - startHalf, endY - endHalf - tiltHeight) - 0.1f;
            float top = Mathf.Max(startY + startHalf, endY + endHalf + tiltHeight) + 0.1f;
            transform.SetPositionAndRotation(new Vector3(origin.x, (bottom + top) * 0.5f, origin.z), Quaternion.LookRotation(forward));
            SetWorldScale(new Vector3(radius * 2f, top - bottom, radius * 2f));

            Material.SetVector(OriginId, origin);
            Material.SetVector(ForwardId, forward);
            Material.SetFloat(RadiusId, radius);
            Material.SetFloat(HalfAngleId, Mathf.Clamp(angle * 0.5f, 0f, 180f));
            Material.SetVector(BandStartId, new Vector4(mouthDistance, startY, startHalf, 0f)); // 새로 추가
            Material.SetVector(BandEndId, new Vector4(0f, endY, endHalf, 0f));                  // 새로 추가
            Material.SetVector(BandTiltId, new Vector4(tilt.x, tilt.y, 0f, 0f));                // 새로 추가
            Material.SetFloat(FillId, Mathf.Clamp01(fill));
            SetVisible(true);
        }

        #endregion
    }
}
