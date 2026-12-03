# 08. 데이터 구조 — struct/class · OOP/DOD · AoS/SoA

> 26.12.02 기준 `Assets/10. Scripts` 전체를 확인해 정리했다. **코드는 아직 바꾸지 않았다.**
> 03(몹 업데이트 구조)·05(GC)에서 "중앙 루프 → 구조체 배열 → Burst" 순서로만 적어 둔 부분을 **실제로 어떤 데이터를 어떻게 바꿀지** 구체화한 문서다.
> 원칙: **수가 많고 매 프레임 도는 데이터만 DOD로 바꾼다.** 나머지는 지금처럼 OOP를 유지한다.
> 참고 강의: 「유니티 개발자를 위한 가비지 컬렉션 — GC 원리부터 데이터 지향 설계(DOP)까지」 (아래 `강의 pNN` = 슬라이드 번호)

## 개념 요약 (이 프로젝트 기준)

| 개념 | 한 줄 정의 | 이 프로젝트에서 쓰는 곳 |
|---|---|---|
| **struct** | 값 타입. 지역 변수면 스택, 배열 원소면 **배열 한 덩어리 안**에 놓인다. `new`해도 GC 할당이 없고 복사로 전달 (강의 p35, p55) | 짧게 쓰고 버리는 작은 데이터 (전투 이벤트), 대량 배열의 원소 |
| **class** | 참조 타입. 힙에 따로 할당, 여러 곳이 같은 인스턴스를 공유 | 공유·수정되는 데이터 (스탯), 표 데이터(Def), MonoBehaviour |
| **OOP** | 객체가 자기 데이터와 동작을 가짐. 상속·virtual로 종류별 차이 | 플레이어, 증강, UI, 매니저 (수가 적고 로직이 복잡) |
| **DOD** | "무슨 데이터를 몇 개, 어떤 순서로 읽는가"를 먼저 정하고 배열 + 루프로 처리 | 몹 이동·분리, 공간 격자, 흐름장, 구슬 |
| **AoS** | `Data[]` — 한 원소에 모든 필드 | 필드를 대부분 같이 쓰는 데이터 |
| **SoA** | `pos[]`, `speed[]`, `hp[]` — 필드마다 배열 | 루프마다 일부 필드만 읽는 대량 데이터 (분리 계산은 위치만 읽음) |
| **Hot/Cold 분리** | 자주 읽는 필드(Hot)와 가끔 읽는 필드(Cold)를 다른 타입으로 나눔. SoA가 부담스러울 때의 타협안 (강의 p57) | 몹 위치·HP·상태(Hot) / 표 데이터·연출 참조(Cold) |

### 왜 빠른가 — 하드웨어 관점 (강의 p39~p51)

| 사실 | 수치 | 이 프로젝트에 대입 |
|---|---|---|
| 메모리 접근 비용 | 레지스터 < 1 사이클, 캐시 약 3~10, **RAM 200~300 사이클 이상** | 캐시 미스 한 번 = 계산 수백 번을 기다리는 셈 |
| CPU는 **64바이트(캐시 라인)** 단위로 가져온다 | `Vector3`(12B) → 한 줄에 **5개**, `int`(4B) → 16개 | SoA `Position[]`을 순서대로 읽으면 5마리마다 1번만 RAM에 감 |
| **포인터 체이싱** | 참조를 한 번 따라갈 때마다 캐시 미스 가능 | `enemy.Unit.Speed` = `Enemy` → `EnemyStat` → `StatClass` **3번 점프** (강의 p45 `Monster → Weapon → Stat`과 같은 구조) |
| **하드웨어 프리페처** | 일정한 간격의 순차 접근을 감지해 다음 줄을 미리 가져옴 | 배열을 **앞에서부터 순서대로** 도는 루프만 혜택을 받음. `Dictionary` 조회·참조 점프는 예측 불가 |

> 지금 코드의 `List<Enemy>`는 AoS도 아니고 **"참조의 배열"**이다. 리스트에는 주소만 있고 실제 데이터는 힙 곳곳에 흩어져 있으며, 위치는 다시 `transform.position`(네이티브 호출)으로 읽는다. 캐시 측면에서는 AoS보다도 불리하다.

## 현재 상태 (확인한 사실)

| 항목 | 현재 | 비고 |
|---|---|---|
| `struct` 선언 | **0개** | 전부 class |
| 전투 이벤트 | `CombatEvent` / `HealEvent` class, `CombatSystem.SendDamage`에서 **맞을 때마다 `new`** (`CombatSystem.cs:87`) | 광역기 1번에 수십~수백 개 할당 |
| 이벤트 다형성 | `abstract InGameEvent` + `EventType` enum + `switch` + `as` 캐스팅 | 종류별 큐로 나누면 상속이 필요 없음 |
| 몹 1마리 객체 | `Enemy` + `EnemyStat` + `StatClass`(필드 13개, 몹은 **5개만 사용**) + 컨트롤러 + 공격/사망 컴포넌트 | 필요 없는 플레이어용 필드까지 들고 있음 |
| 몹 업데이트 | 몹마다 `EnemyControllerBase.Update()`, 지상/공중/돌진이 **virtual override**로 다름 | 03 P2 중앙 루프 대상 |
| 분리 계산 | `FindInRange` → 주변 몹마다 `other.transform.position` 읽기 | 1000마리 × 주변 수만큼 네이티브 호출 |
| 공간 격자 | `Dictionary<Vector2Int, List<Enemy>>`, 칸 이동 시 `List.Remove` (O(n)) | 공간 분할 구조 자체는 맞음(03). **데이터 배치**가 개선 대상 |
| 피격 판정 | `IsHitBy` 후보마다 `HitPivot.position`, `transform.eulerAngles` + `Quaternion.Euler` 2번 | 투사체 수 × 후보 수만큼 반복 |
| 흐름장 격자 | `Tile` class **200×200 = 40,000개 객체**, `Tile[,]`, BFS는 `Queue<Tile>` | 0.2초마다 전체 재계산(03). BFS는 `Distance`만 쓰는데 높이·노멀까지 한 객체에 있음 |
| 줍는 아이템 | `Pickup` 개별 `Update()`, `static List<Pickup> activePickups`에서 **`Remove` (O(n))** | 바닥에 가만히 있는 구슬도 매 프레임 플레이어 거리 검사 |
| 투사체 | `HitUnit` 개별 `Update()`, NonTarget/Targeting/Summon virtual | 검색 버퍼는 재사용하고 있음 (좋음) |
| 버프 | `StatBuff` class + 버프 추가·만료마다 `Recalculate()`에서 `new StatClass()` | 플레이어 4명 이하라 빈도 낮음 → 우선순위 낮음 |
| 잘 되어 있는 것 | 검색 결과 리스트 재사용(`nearMonsters`, `enemyBuffer`, `touching`), 표 데이터 class 공유, 공간 분할, 풀링 | 유지 |

## 할 일

### P2 — 전투 이벤트를 struct로 (2~3h)
가장 작고 효과가 확실하다. 전투 중 GC 할당의 고정 원인을 없앤다.

- [ ] `CombatEvent` / `HealEvent` → **`readonly struct`**.
- [ ] `abstract InGameEvent` 제거 → `CombatSystem`에 **종류별 큐** 2개 (`Queue<CombatEvent>`, `Queue<HealEvent>`). `switch`·`as` 캐스팅이 사라진다.
- [ ] 구독 쪽(`DamageTextSpawner.OnHit` 등)은 `Action<CombatEvent>` 그대로 쓸 수 있음 (값 복사, 할당 없음).

```csharp
public readonly struct CombatEvent
{
    public readonly CombatEntity Sender, Receiver;
    public readonly int Damage;
    public readonly Vector3 HitPosition;
    public readonly bool IsCritical;
    public CombatEvent(CombatEntity s, CombatEntity r, int d, Vector3 p, bool c) { ... }
}
```

- 주의: `IDamageable` 같은 **인터페이스나 `object`로 struct를 넘기면 박싱**(할당)이 다시 생긴다. 이벤트 자체를 인터페이스로 넘기지 않기.
- 전후 비교: 07의 벤치마크에서 **GC Alloc/프레임**.

### P2 — 몹 중앙 루프 (03의 P2 항목, 구현 메모)
03 문서 "업데이트 구조"의 구체안. **override 구조는 그대로 유지한다.**

- [ ] `EnemyControllerBase.Update()` → `public virtual void Tick(float deltaTime)`로 이름만 바꾸고, 매니저(`EnemyTicker` 등) 하나가 `for`로 호출.
  - 지상/공중/돌진의 override(`GetChaseDirection`, `ApplyMovement`, `Move`, `MoveSpeed`, `GetTargetHeight`)는 **virtual 호출로 그대로 동작**한다.
  - 줄어드는 것은 엔진 → 스크립트 `Update` 호출 비용이다. C# virtual 호출은 1000번이어도 무시할 수준이다.
- [ ] 등록/해제는 `OnEnable`/`OnDisable`, 리스트는 **swap-back 제거**(마지막 원소를 빈 자리로 옮기고 `TickIndex` 갱신).
- [ ] 순회 중 사망 → `ReturnToPool` → 해제가 일어나므로 **뒤에서부터 순회**하거나 해제를 루프 끝까지 미룬다.
- [ ] 출현 연출 중(`SpawnRiseDone == false`)인 몹은 지금처럼 `Tick` 안에서 바로 return (등록 시점은 바꾸지 않는다).

### P2 — 몹 피격 연출 비용 (중앙 루프와 함께, 1~2h)
26.12.03에 몹 피격 연출을 넣었다. 몹 수백 마리 기준으로 아래를 측정하고, 무거우면 중앙 루프에 합친다.

- 현재 구조
  - **흰색 깜빡임:** `HitFlash`(MonoBehaviour)를 몹마다 하나씩 붙인다(`Enemy.Awake`에서 자동 추가). 깜빡이지 않을 때도 `Update`가 불리고 바로 return한다.
  - **움찔:** 맞을 때마다 모델 자식에 DoTween `DOLocalMove` Yoyo 트윈을 하나 만든다.
  - **색 바꾸기:** `MaterialPropertyBlock`으로 `_EmissionColor`만 바꾼다. 깜빡이는 동안만 SRP Batcher 묶음에서 빠지고, 끝나면 `SetPropertyBlock(null)`로 블록을 떼어 원래대로 돌아간다.
- [ ] **측정:** 07의 벤치마크로 측정한다. Profiler에서 `HitFlash.Update` 호출 수와 시간, DoTween 활성 트윈 수, 프레임당 SetPass/Batches 증가량(깜빡이는 몹 수만큼)을 본다.
- [ ] **깜빡임을 중앙 관리로:** `HitFlash.Update`를 없애고 관리자 하나가 "깜빡이는 중인 몹" 목록만 `for`로 돈다. 깜빡이지 않는 몹은 비용이 0이 된다. 목록 제거는 swap-back으로 한다.
- [ ] **움찔을 트윈 없이:** 남은 시간 하나만 두고, 같은 관리자에서 `localPosition = 원래 자리 + 방향 × 곡선(남은 시간)`으로 처리한다. 트윈 생성 비용과 `DOKill` 비용이 없어진다.
- [ ] **(선택) 동시 연출 수 제한:** 한 프레임에 맞는 몹이 많으면 깜빡임만 하고 움찔은 화면 가까운 N마리만 한다.

### P2 — 리스트 제거를 O(1)로 (1h)
- [ ] `Pickup.activePickups.Remove(this)` → 슬롯 인덱스 + swap-back. 구슬이 수백 개일 때 반납할 때마다 리스트 전체를 훑는다.
- [ ] `EnemyRegistry`의 칸 리스트 `Remove`도 같은 방식 (아래 P3 격자 재구성을 하면 필요 없어짐).

### P3 — 몹 데이터 SoA + 위치 캐시 (4~6h, 중앙 루프 이후)
분리·피격 검색이 `transform`을 직접 읽지 않고 **연속된 배열**을 읽게 한다. 계산은 배열에서, 보여 주기는 GameObject로 나누는 **하이브리드** 구조다 (ECS 전체 전환은 하지 않는다).

```csharp
// 풀 슬롯 번호(= 03의 "몹 번호 고정")로 인덱싱. 몹마다 SlotIndex를 가진다
public static class EnemyData
{
    public static Vector3[]    Position;     // 분리 / 검색 / 이동 (가장 자주 읽음)
    public static Vector3[]    HitCenter;    // 피격 원통 중심 (프레임마다 1번 갱신)
    public static Quaternion[] HurtRotation; // 피격 원통 회전 (프레임마다 1번 갱신)
    public static byte[]       State;        // Rising / Alive / Stun / Dead
    public static Enemy[]      View;         // 차가운 데이터 : 연출·애니메이션용 참조
    public static int          Count;
}
```

- [ ] 중앙 루프 시작에 `Position[i] = transform.position`, `HitCenter`, `HurtRotation`을 **몹당 1번** 기록 → 분리·`IsHitBy`·`FindNearest`는 배열만 읽는다.
  - 지금은 투사체 1개가 후보 20마리를 검사하면 `HitPivot.position` 20번 + `eulerAngles`·`Euler` 40번. 투사체 100개면 수천 번이다.
- [ ] **AoS가 아니라 SoA인 이유**: 분리 계산 루프는 `Position`만 읽는다. AoS(`struct EnemyData { pos, hp, state … }[]`)면 쓰지 않는 필드까지 캐시 라인에 딸려 온다. SoA면 12바이트짜리 `Vector3`가 캐시 라인 하나에 5개씩 빽빽하게 들어오고(강의 p56), 나중에 Burst SIMD에도 유리하다.
- [ ] **타협안 (Hot/Cold, 강의 p57)**: 배열을 필드마다 나누는 게 부담스러우면, 매 프레임 쓰는 것만 작은 struct로 모은다.

```csharp
public struct EnemyHot { public Vector3 Position; public Vector3 HitCenter; public int Hp; public byte State; } // Hot : 매 프레임
EnemyHot[] hot;                       // 연속 배열
// Cold : EnemyDef(표), Animator·이펙트 참조, Exp·Gold → 지금처럼 Enemy 클래스에 둔다
```
  - 분리 계산만 놓고 보면 SoA보다 캐시 효율이 조금 떨어지지만(위치 외 필드도 같이 옴), 지금의 "참조 → 참조 → 참조"보다는 훨씬 낫고 코드 변경이 적다.
- [ ] 몹 스탯은 몹이 쓰는 5개(MaxHp, Damage, AttackSpeed, Speed, Defense)만 남기는 것을 검토. `StatClass` 공유 구조(증강·상점)는 플레이어 전용으로.

### P3 — 공간 격자를 카운팅 정렬로 (3~4h, SoA 이후)
- [ ] `Dictionary<Vector2Int, List<Enemy>>` → 맵 크기(MapGrid로 이미 앎) 기반 **평평한 배열 3개**.

```csharp
int[] cellStart;  // 칸 c의 몹이 sorted의 어디부터인지
int[] cellCount;
int[] sorted;     // 칸 순서로 정렬된 몹 슬롯 번호
// 매 프레임 : 개수 세기 → 누적합 → 채우기. O(N), 할당 0
```

- [ ] `FindInRange`는 `sorted[cellStart[c] .. +cellCount[c]]` 구간의 `Position[idx]`만 읽는다. `UpdateCell`·`List.Remove`·해시 조회가 사라진다.
- 칸 크기(2m)·검색 범위 계산(`maxHitReach`)은 그대로 유지.

### P3 — 흐름장 격자 SoA (3~4h, Burst와 함께)
hot/cold 분리가 가장 분명한 곳이다. `Tile` 한 객체에 BFS가 안 쓰는 높이·노멀까지 들어 있다.

| 데이터 | 읽는 곳 | 분류 |
|---|---|---|
| `Distance` | BFS(`FillDistances`), `FillDirections` | 뜨거움 |
| `Direction` | 몹 1000마리가 매 프레임 (`GetDirection`) | 뜨거움 |
| `Kind`, 이동 가능 여부 | BFS, 몹 이동 | 뜨거움 |
| `GroundHeight`, `GroundNormal`, `SurfaceHeight` | 높이 계산, 굽기 | 차가움 (굽고 나면 거의 고정) |

- [ ] `SquareGrid` 안을 `int[] distance`, `byte[] direction`, `byte[] kind`, `float[] groundHeight`, `Vector3[] groundNormal`… 로 분리. 인덱스 = `z * Width + x`.
- [ ] `Queue<Tile>` → `Queue<int>`(또는 고정 크기 `int[]` 링 버퍼). `ResetTiles`는 `Array.Fill(distance, -1)`.
- [ ] `GetTileOrNull`(null 반환) → `TryGetIndex(..., out int index)`. struct·인덱스에는 null이 없다.
- 이 형태가 그대로 `NativeArray` + Burst Job으로 옮겨진다 (03 P2 플로우필드 "Burst Job으로" 항목의 선행 작업).
  - `NativeArray`는 **GC가 관리하지 않는다** → `MapGrid`/`FlowFieldManager`의 `OnDestroy`에서 반드시 `Dispose()` (안 하면 누수, 강의 p48). 격자 크기가 고정이므로 굽기 때 한 번 만들고 재사용.
- 작업 전에 03 P2의 **"플레이어가 칸을 옮길 때만 재계산"**을 먼저 하고, 그래도 비용이 크면 착수.

### P3 — 종류별 시스템 (측정 후 결정)
Burst Job 안에서는 class·virtual을 쓸 수 없다. 그래서 다형성 처리 방법을 고른다.

| 방법 | 내용 | 판단 |
|---|---|---|
| **(a) 공통 계산만 배치 (추천)** | 분리·흐름장 방향만 배열로 한 번에 계산(→ Burst). 종류별 동작은 override `Tick`이 결과(`Separation[i]`)만 읽음 | 지금 구조 유지, 가장 비싼 계산만 DOD |
| (b) 타입 버킷 | 지상/공중/돌진마다 데이터 배열·루프를 따로. 돌진 상태 머신은 `byte[] state` + `switch` | 최대 성능, 재설계 비용 큼. (a) 후에도 부족할 때만 |

## 바꾸지 않는 것 (OOP 유지)

| 대상 | 이유 |
|---|---|
| `Player`, `PlayerStatHandler`, `StatClass` | 최대 4명. 증강·상점·버프가 같은 인스턴스를 참조해 수정 → 참조 의미가 필요. 필드 13개(약 52B)라 struct로 하면 복사 비용만 늘어남 |
| `EnemyDef`·`AugmentDef` 등 표 데이터 | 읽기 전용 공유. 참조 하나로 돌려쓰는 게 이득 |
| 증강(`AugmentManager`, `WeaponAugment` 계열) | 수가 적고 종류별 로직이 복잡 → 상속·virtual이 맞음 |
| UI·게임 흐름·세이브·로비 | 콜드 패스 |
| `HitUnit`·`DamageText` | 03·04의 **중앙 루프**까지만. SoA는 몹에서 효과를 확인한 뒤 같은 패턴으로 판단 |

## struct를 쓸 때 주의 (이 코드에서 실제로 걸리는 것)

- [ ] `List<T>`의 struct 원소는 `list[i].x = 1`이 **컴파일 에러** (복사본 수정). 배열 `arr[i].x = 1` 또는 `ref var e = ref arr[i]`.
- [ ] 16바이트를 넘는 struct는 복사 비용이 커진다 (강의 p58). 함수에 넘길 때 **고쳐야 하면 `ref`, 읽기만 하면 `in`**. 값으로 넘겨서 고치면 복사본만 바뀌는 **논리 버그**도 생긴다.
- [ ] 배열 안의 struct는 꺼내지 말고 `ref var e = ref arr[i];` 또는 `ref` 반환 함수(`ref EnemyHot Get(int i)`)로 직접 수정.
- [ ] 인터페이스 / `object` / `enum` 키 `Dictionary`로 넘기면 박싱 (05 표와 같음).
- [ ] 필드를 바꿔야 하는 struct는 `readonly`로 만들지 않는다 (이벤트처럼 만들고 읽기만 하는 것만 `readonly struct`).
- [ ] 배열 인덱스로 연결하면 **오래된 인덱스**(죽은 몹의 슬롯을 다른 몹이 재사용)를 조심. 필요하면 슬롯마다 세대 번호(`generation`)를 둔다.

## 순서와 측정

| 순서 | 항목 | 선행 | 측정 (07 기록 양식) |
|---|---|---|---|
| 1 | 전투 이벤트 struct | 없음 | GC Alloc/프레임 |
| 2 | 몹 중앙 루프 (03) | 없음 | CPU 메인 · `Update` 항목 |
| 3 | 리스트 제거 O(1) | 없음 | 구슬 300개 이상에서 CPU |
| 4 | 몹 SoA + 위치 캐시 | 2 | 분리·피격 판정 시간 |
| 5 | 격자 카운팅 정렬 | 4 | `FindInRange` 시간 |
| 6 | 흐름장 SoA + Burst | 03 "칸 옮길 때만 재계산" | `FlowField.Build` 시간 |
| 7 | 종류별 시스템 | 4~6 후에도 미달 | — |

- 1~3은 독립적이라 언제든 가능. 4 이후는 **앞 단계 측정 결과를 보고** 착수한다.
