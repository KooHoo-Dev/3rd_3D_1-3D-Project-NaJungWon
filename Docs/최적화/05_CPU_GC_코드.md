# 05. CPU·GC·코드

## 현재 상태 (`Assets/10. Scripts` 검색 결과)

| 항목 | 개수 | 비고 |
|---|---|---|
| `Update`/`LateUpdate`/`FixedUpdate`가 있는 스크립트 | 29개 | 몹·구슬·데미지 텍스트처럼 **수가 많은 오브젝트**가 문제 (03·04 문서) |
| `GetComponent<` | 67곳 | 대부분 초기화일 가능성. **Update 안에 있는지** 확인 |
| `new List<` | 45곳 | **매 프레임 호출되는 함수 안에 있는지** 확인 |
| 문자열 보간(`$"..."`)·`string.Format` | 111곳 | 로그·UI가 대부분일 것. 전투 중 매 프레임 경로만 정리 |
| `Debug.Log` | 106곳 | 빌드에서도 문자열 생성·출력 비용 발생 |
| `FindObjectOfType` 계열 | 3곳 | 초기화에만 있으면 괜찮음 |
| `Instantiate` / `Destroy` | 13 / 19곳 | 전투 중 호출이면 풀링으로 |
| LINQ | 0곳 | 좋음 |
| `struct` 선언 | 0개 | 전투 이벤트(`CombatEvent`)가 class라 **맞을 때마다 `new`** → 08 |
| 풀 키 | `ObjectPoolManager.GetObjectOrNull(GameObject)`가 호출마다 `prefab.name` | Unity 오브젝트 이름은 **읽을 때마다 새 문자열** → 투사체·이펙트·데미지 텍스트 꺼낼 때마다 할당 |
| 물리 쿼리 | `OverlapSphere` 등 할당형 0곳 | 좋음 (자체 OBB 판정) |
| 애니메이터 파라미터 | `AnimatorKeys`로 해시화 | 좋음 |

## 배경 — 왜 "할당 0"이 목표인가 (참고 강의: 「유니티 개발자를 위한 가비지 컬렉션」)

| 항목 | 내용 | 이 프로젝트 |
|---|---|---|
| Unity GC = **Boehm** (Mark & Sweep) | 세대 구분 없이 **힙 전체를 조사**한다. 조사하는 동안 게임 로직이 멈춘다(Stop-the-World). 힙이 클수록 오래 멈춘다 | Unity 6000.3 = Boehm 사용 |
| **압축(Compaction) 없음** | 수거 후 빈 구멍이 남는다(파편화). 빈 공간 합계가 충분해도 큰 연속 공간이 없을 수 있다 | 전투 중 생성·파괴 대신 **로딩 때 풀 미리 채우기**가 유리 |
| **Incremental GC** | 한 번에 하던 청소를 여러 프레임에 나눠 스파이크를 평탄하게 만든다. 총 비용은 그대로거나 Write Barrier 비용으로 오히려 늘 수 있다 | **켜져 있음** (`ProjectSettings: gcIncremental: 1`). 끄지 않되, 켜져 있다고 할당을 허용하지 않기 |
| CoreCLR GC (앞으로의 Unity) | 세대별(Gen0 위주) + 압축 + 선형 할당 | 아직 해당 없음. 와도 "할당이 없으면 GC도 없다"는 원칙은 같음 |

> "가장 빠른 GC는 GC가 아예 일어나지 않게 하는 것" (강의 p35). 수단은 **풀링 · struct · 문자열 캐싱**, 그리고 08의 데이터 배치.

## 할 일

### P2 — GC 할당 0 만들기
- [ ] Profiler의 **GC Alloc 열**로 전투 중 매 프레임 할당이 생기는 함수 찾기 (07 문서의 벤치마크 씬).
- [ ] 흔한 원인과 대처:

| 원인 | 대처 |
|---|---|
| 숫자 → 문자열 (`ToString`, `$"{hp}"`) | TMP `SetText("{0}", 값)`, 값이 바뀔 때만 갱신 |
| 문자열 이어 붙이기 (`a + b + c`, 루프 안 `+=`) | `StringBuilder`를 필드로 두고 재사용, 바뀌지 않는 문자열은 캐싱 (강의 p35) |
| 함수 안 `new List<>` | 필드로 만들어 `Clear()` 후 재사용 |
| `foreach` (일부 컬렉션) | `List`는 괜찮음. 인터페이스(`IEnumerable`)로 받은 경우 `for`로 |
| 람다·클로저 (`DOTween.OnComplete(() => …)`, 이벤트 구독) | 전투 중 매번 만드는 곳만 메서드 참조로 |
| 박싱 (`object`로 넘기는 값형, `enum`을 Dictionary 키로) | 제네릭·int 키로 |
| 매번 `new`하는 작은 데이터 클래스 (`CombatEvent`) | `readonly struct` + 종류별 큐 (08) |
| `prefab.name`·`gameObject.name` 읽기 | 풀 키를 `GetInstanceID()`(int)로 바꾸거나, 이름을 한 번만 읽어 캐시 |

### P2 — 로그 정리
- [ ] `Debug.Log`를 **개발용 로그 함수**로 감싸 `[Conditional("UNITY_EDITOR")]` 또는 `DEVELOPMENT_BUILD`일 때만 컴파일되게.
  - 이렇게 하면 호출 자체(문자열 생성 포함)가 릴리스 빌드에서 사라진다.
- [ ] 경고·에러는 유지 (출시 후 로그 파일로 문제 추적).

### P2 — Update 정리
- [ ] 수가 많은 오브젝트는 **중앙 루프** (03 문서).
- [ ] 매 프레임 필요 없는 검사(구조물 상호작용 거리, 웨이브 스폰 조건 등)는 **주기 타이머**(0.1~0.2초)로.
- [ ] `Camera.main`은 Unity 6에서 캐시되지만, 자주 쓰는 곳은 필드에 저장.

### P2 — 물리 설정
- [ ] 콜라이더가 거의 없고 판정을 자체 OBB로 하므로:
  - **Auto Sync Transforms 끄기** 확인
  - **Layer Collision Matrix**에서 안 쓰는 충돌 조합 끄기
  - Fixed Timestep을 필요 이상으로 작게 두지 않기 (물리 사용처가 플레이어 이동 정도면 기본값 유지)

### P3 — Burst/Jobs
- 03 문서의 몹 이동·플로우필드 재계산. 중앙 루프 + **필드별 배열(SoA)**로 정리한 뒤에 착수 (구체안은 08).
