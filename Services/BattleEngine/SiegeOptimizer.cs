using System.Collections.Generic;
using System.Linq;
using GameDamageCalculator.Database;
using GameDamageCalculator.Models;
using GameDamageCalculator.Services.Optimizer;

namespace GameDamageCalculator.Services.BattleEngine
{
    /// <summary>공성전 탐색 입력.</summary>
    public class SiegeOptimizerConfig
    {
        public List<BattleCharacter> FixedMembers { get; set; } = new();   // 필수 포함 영웅(버퍼·면역·디버퍼 등)
        public List<BattleCharacter> Candidates { get; set; } = new();     // 나머지 후보 풀
        public Stage SiegeStage { get; set; }
        public Pet AllyPet { get; set; }
        public int PetStar { get; set; }
        public int PetEnhance { get; set; }   // 펫 스킬강화 (0=미강화, 1~3)
        public double PetOptionAtkRate { get; set; }
        public double PetOptionDefRate { get; set; }
        public double PetOptionHpRate { get; set; }
        public int MaxTurns { get; set; } = 70;
        public int PartySize { get; set; } = 5;

        // 장비 미지정 영웅에게 장비 옵티마이저로 최적 장비를 자동 장착할지 (R3 보스 기준 1회)
        public bool AutoEquip { get; set; } = true;

        // 전용무기 조율 4슬롯(전설 가정)을 영웅별로 풀시뮬 점수로 탐색할지. (메인옵/세공은 현 모델 미포함)
        //   기본 OFF(기존 동작 불변). ON이면 AutoEquip 기어 선택 후 영웅별 조율을 그리디 탐색.
        public bool SearchExclusiveWeapon { get; set; } = false;

        // 저점-우선 기어: 치확/약확을 (파티 버스트 버프 포함) 100%까지만 채우고 나머지는 치피/공%로.
        // 버프-정렬 로테이션 전제(가 가정)라 정렬 안 되면 평균 점수 소폭 하락 가능 → 기본 OFF, Phase 2와 함께 평가.
        public bool FloorFirstGear { get; set; } = false;

        // [실험] 딜러 기어 역할 제약 해제 — GetGearConstraints의 딜러 허용 세트/메인/부옵을 전 세트·광범위 옵션으로 개방.
        //   "옵티마이저가 제약 없이도 좋은 메인/부옵을 스스로 찾는가" 확인용. 기본 OFF(무회귀).
        public bool UnconstrainedGear { get; set; } = false;

        // 최종 best config(진형·자리·기어)에 스킬 로테이션 빔서치를 적용해 로테이션 최적 점수·플랜 산출
        public bool OptimizeRotation { get; set; } = true;
        public int RotationBeamWidth { get; set; } = 10;
        // 70턴 시즈의 아군 스킬턴(라운드 연쇄 포함 ~20개)을 전부 덮어야 막판 스킬턴까지 빔이 최적화한다.
        //   빔은 결정점 소진 시 조기종료(!extended)하므로 이 값은 상한일 뿐 — 넉넉히 둬도 낭비 없음.
        //   (이전 18은 막판 ~2 스킬턴을 자동 폴백=버프우선에 넘겨 끝물 공격스킬 채택을 놓쳤음)
        public int RotationMaxDepth { get; set; } = 28;

        // [반격 평균 탐색] >1이면 빔/채택 평가를 반격 ON(보스 정의 25%) N시드 평균으로 — 로테 선택이 반격 RNG에
        //   과적합되지 않게 평균점으로 고른다. 금요일(제이브)만 의미. 1이면 기존(빔=반격 OFF, 채택=ON 단일시드).
        //   플랜 구조(Dps)는 OFF로 결정론 유지하고 점수만 ON N시드 평균(RotationBeamSearch).
        public int CounterattackSearchSeeds { get; set; } = 1;

        // [채택 평가 평균 시드] >1이면 채택/비교 점수(ScoreOnPlan)를 N시드 평균으로 — 적의 아군 타겟 선정이
        //   랜덤(_rng)이라 단일 시드면 "누가 죽느냐"가 시드에 과적합됨(예: 일요일 미호가 시드777에서만 어둠의일격
        //   2연타로 사망). 채택/IsBetterPick의 RankScore가 기대 사망수를 반영하도록 평균. 빔(로테 발굴)은 단일
        //   시드 유지(로테 최적은 타겟 RNG에 둔감·속도). CounterattackSearchSeeds와 Max로 합쳐 적용.
        public int EvalSeeds { get; set; } = 1;

        // [표본 평가] ON이고 평가 시드가 2 이상이면 채택/비교 점수(ScoreOnPlan)의 각 시드를 "치명·약점·단일 타격 대상을 실제로
        //   추첨한 판"(CritSampleSeed = 시드 번호)으로 돌려 그 평균을 점수로 쓴다 — 시뮬 횟수는 기댓값 평균과 거의 같다(+1판).
        //   기댓값 판은 일요일에 약점이 안 터진 타격이 친위대로 흩어지는 것을 이득으로 쳐서, 기댓값으로 고른 빌드가 추첨 판에서
        //   무너진다(2026-12-08: 파이 수령 강제 전체 탐색 = 기댓값 13.51M · 추첨 200판 평균 6.19M · 사망 0판 0).
        //   JudgeSamples는 공격력 순위 단계만 표본으로 판정하지만, 이 옵션은 ScoreOnPlan을 쓰는 모든 단계에 적용된다.
        //   반환 result의 표시용 내용(기여·라운드)은 기댓값 판 한 번의 것이고 헤드라인 점수·사망 시드 수만 표본 값이다.
        //   기본 OFF — 빔(로테 발굴)·기본 장비 탐색은 그대로 단일 시드 기댓값 판.
        public bool EvalSampled { get; set; }

        // [허수아비 딜러 기어] ON이면 딜러(공격/마법/만능형)의 세트·메인부옵·전용조율을 "허수아비 단타 DPS"
        //   (스쿼드 풀버프 + 보스 HP0=잃은체력 최대)로 전수 탐색. 풀시뮬 좌표상승 프록시의 그리디·uptime 노이즈를
        //   제거하고 R3 넉 레짐을 직접 최대화. 탱·서포터는 기존 FullScore 유지. OFF면 전부 기존 동작(무회귀).
        public bool DummyGearForDealers { get; set; }

        // 진형 단일 강제 (실측 비교용). null이면 전 진형 탐색.
        public string ForcedFormation { get; set; }

        // [공성 진형 규칙] 기본진형(3후열) 포함 여부. 기본 OFF — 비스킷 장비강화 버프가 2명에게만 들어가 메인딜러는
        //   최대 2명이므로, 3후열은 약한 3번째 딜러에 후열공%를 분산해 비효율(유저 확정). 탐색은 밸런스(2)·보호(1)만.
        //   비교·디버그용으로만 true.
        public bool IncludeBasicFormation { get; set; }

        // [후열 = dummy DPS 상위 N딜러] 기본 ON. 후열마스크 전수탐색이 cadence 아티팩트(후열 누구냐가 속공/턴순서를
        //   바꿔 점수 ±흔들림)로 최고딜러를 전열에 버리는 오선택을 막는다. 도발은 열 무관(라이언 후열서도 탱킹)이라
        //   최고딜러는 후열에 둬야 공%버프까지 받아 무조건 이득. 후열 = 허수아비 단타 상위 requiredBack명으로 강제.
        //   false면 기존 전수 마스크 탐색(비교·디버그용).
        public bool DummyBackRow { get; set; } = true;

        // 후열 강제 (실측 비교용). null이면 전 마스크 탐색. 캐릭터 이름 리스트.
        public List<string> ForcedBackRow { get; set; }

        // 캐릭터별 강제 세트(실측 비교용). Key=Character.Id, Value=세트명("수문장","성기사" 등).
        // EquipCandidates에서 해당 캐릭터는 이 세트 후보만 사용 — 메인/부옵은 기존 로직대로 최적.
        public Dictionary<int, string> ForcedSetByCharId { get; set; } = new();

        // 캐릭터별 강제 메인옵션(실측 비교용). Key=Character.Id, Value=(무기메인, 방어구메인).
        // 지정 시 EquipCandidates는 해당 메인옵만 후보로 사용.
        public Dictionary<int, (string WeaponMain, string ArmorMain)> ForcedMainByCharId { get; set; } = new();

        // 기어 선정(세트·메인·부옵·전용) 평가에 쓸 정렬 로테이션. null이면 자동 로테(기존). 등록 시 기어가
        //   "정렬된 버스트" 기준으로 선정돼 버프-캡 스탯(약확/치확)이 치피/공%로 자동 재배분됨(메인옵 포함).
        //   HeroIndex = FixedMembers+Candidates 순서 기준.
        public List<RotationDecision> GearEvalRotation { get; set; }

        // 기어 선정 평가 진형 (null이면 "기본 진형"). 최종이 밸런스면 밸런스로 평가해야 메인옵 등 정합.
        public string GearEvalFormation { get; set; }
        // 기어 선정 평가 시 후열로 둘 영웅 이름(밸런스 등 진형 보너스 정합용). null이면 전부 전열.
        public List<string> GearEvalBackRow { get; set; }

        // 아군 사망 1명당 랭킹 페널티(딜). 보고 점수(TotalScore)는 불변, RankScore에만 반영. 0이면 페널티 없음.
        //   작게(20만): 막판 희생 같은 최적 공격빌드는 허용(>1등), 다수 조기사망 파괴적 전멸만 차단(안전망).
        //   큰 값(예 2M)은 0사망을 강요해 최고스펙 점수를 1등 미만으로 깎으므로 지양.
        public double AllyDeathPenalty { get; set; } = 200_000;

        // 생존(권능) 반지 후처리 사용 여부. 기본 ON(기존 동작). OFF면 ApplySurvivalRings 미실행 —
        //   6초월 실측 프로필처럼 권능반지를 끼지 않는 계정 가정 탐색에 사용.
        public bool EnableSurvivalRings { get; set; } = true;

        // [실험] 생존 장비 후처리(ApplySurvivalGear). 기본 OFF. 최종 config(진형·자리·로테 고정)에서 평가 시드 중 한 번이라도
        //   죽는 자동장착 영웅에게 생존 옵션(수문장·성기사 세트, 생명력%/방어력%/받피감% 메인, 생존 부옵)을 열어
        //   재탐색하고, 채택 기준(N시드 평균 RankScore)이 오를 때만 채택한다. 타입 무관(딜러 타입 미호도 대상).
        //   2026-11-17 일요일 실험: 미호(11/16시드 사망)·샤오·소교 모두 "생존 옵션으로 기대 점수 안 오름" → 채택 없음,
        //   탐색 +80분. 페널티 0(일요일 최고점 정책)에선 저기여 영웅 사망의 기대 손실이 딜 옵션 손실보다 작다는 뜻.
        public bool EnableSurvivalGear { get; set; } = false;
        // [스크리닝] 기어를 프록시(솔로 데미지) 1순위 세트 후보로만 — 풀시뮬 세트 비교·메인부옵 재최적화 생략.
        //   영웅 DB 탐색(tools/SiegeHeroExplore)의 대량 교체 평가용. 기본 OFF(정식 탐색 무영향).
        public bool QuickGear { get; set; } = false;
        // [실험] 생존반지 후보를 첫 시드 사망자가 아니라 "평가 시드 중 한 번이라도 죽는 영웅"으로 넓힘. 기본 OFF.
        public bool SurvivalAllSeedGating { get; set; } = false;

        // 속공 선행 탐색(후처리). 기본 OFF. 자동장착 영웅마다 "속공 부옵으로 아군 중 가장 먼저 행동"하게 만든 뒤
        //   로테를 재탐색해 랭크 점수가 오를 때만 채택한다. 행동 순서는 라운드 클리어 턴·스킬턴 정렬·쿨 여유를 바꾸는데
        //   부옵 그리디는 문턱(다른 아군 속공 초과)을 넘기 전까지 이득을 못 봐 스스로 찾지 못한다.
        //   2026-11-19 수요일 쥬리 편성: 비스킷 속공 19→31(부옵 3티어)이면 1턴에 R1 클리어 → 같은 장비 10.0M → 12.0M.
        public bool SearchSpeedLead { get; set; }

        // 행동 순서(진형 번호) 탐색(후처리). 기본 OFF. 같은 속공이면 진형 번호 1번부터 행동한다(유저 확인 2026-11-19):
        //   기본 전열 1·2 / 후열 3·4·5, 밸런스 전열 1·2·3 / 후열 4·5, 공격 전열 1 / 후열 2~5, 보호 전열 1~4 / 후열 5.
        //   전열끼리·후열끼리 번호를 바꿔 가며(전열이 항상 앞 번호) 순서마다 로테를 재탐색해 랭크 점수가 오르면 채택.
        //   순서에 따라 평타 쿨감(라이언 9초 등)이 스킬턴 직전에 들어오느냐가 갈려 딜러 스킬 횟수가 달라진다.
        public bool SearchActionOrder { get; set; }

        // 로테 다듬기(언덕 오르기). 기본 OFF. 빔이 찾은 플랜에서 스킬턴 한 칸의 선택을 다른 (영웅·스킬)로 바꾸거나
        //   가까운 두 칸을 맞바꿔 보며 랭크 점수가 오르는 동안 반복한다. 빔은 장비가 조금만 달라도 결과가 크게 흔들린다
        //   (2026-11-19 수요일 쥬리 편성: 1타 기댓값이 같은 두 장비에서 12.04M vs 10.43M — 같은 로테를 넣으면 12.41M / 12.48M).
        public bool PolishRotation { get; set; }

        // 공격 로테 + 생존 보강 트랙(후처리). 기본 OFF. 사망 페널티가 있으면 빔은 "아무도 안 죽는" 로테를 고르느라
        //   토템 영웅(라이언 등)의 스킬로 딜러 스킬턴을 메운다. 이 트랙은 (1) 페널티 없이 최대 딜 로테를 찾고
        //   (2) 그 로테에서 죽는 영웅에게 생존 반지·생존 장비를 입힌 뒤 (3) 페널티를 되살려 다시 다듬어,
        //   기존 결과보다 랭크 점수가 높을 때만 채택한다(무회귀).
        //   2026-11-19 수요일 쥬리 편성: 라이언 수문장 + 비스킷 권능 반지면 같은 딜러 장비로 11.0M → 12.6M.
        public bool SearchAggressiveSurvival { get; set; }

        // 순서 편집 + 생존 보강 트랙(후처리). 기본 OFF. 반사실 확인(SiegeCounterfactual, 2026-11-23)에서 나온 수:
        //   완성된 빌드는 장비의 생존 여유가 그 스킬 순서 하나에 맞춰져 있어, 스킬 순서를 조금만 바꿔도 누군가 죽는다.
        //   로테 다듬기는 그런 편집을 사망 페널티로 버리고, 공격 로테+생존 보강은 페널티 없는 빔 로테 하나에서만 출발한다.
        //   이 트랙은 현재 플랜에서 행동 하나만 바꾼 플랜 전부(이동·맞바꿈·교체·끼움·빼기·홀드)를 평가해
        //   (가) 장비 그대로 랭크 점수가 오르는 편집, (나) 실제 점수는 오르는데 사망으로 랭크에서 진 편집 상위 N개
        //   (EditSurvivalCandidates)에 생존 반지·생존 장비를 다시 맞춘 결과 중 가장 높은 것을 채택하고, 채택이 없을 때까지
        //   반복한다(EditSurvivalRounds, 무회귀). 토요일 메타 팀: 16,140,887 → 16,329,040 (풍연 생존 장비).
        public bool SearchEditSurvival { get; set; }
        public int EditSurvivalCandidates { get; set; } = 3;
        public int EditSurvivalRounds { get; set; } = 3;

        // 탱커형 지원 전환(후처리). 기본 OFF. 2026-11-25 토요일 유저 빌드에서 나온 수:
        //   유저의 비스킷은 딜을 버리고(주술사·방어력% 무기·막기/받피감 방어구) 생존 수단 없이 끝까지 버틴다. 탐색은 지원 영웅에게도
        //   공격 장비(복수자·치확)를 입히고 죽으면 권능 반지로 한 번 넘기게 했다 — 기여 0.2%를 위해 생존 여유를 판 셈이다.
        //   이 트랙은 딜 기여가 TankSupportMaxSharePct 이하인 비딜러(지원형·방어형, 요일 감쇄로 딜이 막힌 딜러 포함)에게
        //   탱커 장비(수문장·수호자·성기사 4세트·2+2, 무기 방어력%/생명력%, 방어구 막기확률%/받피감%/방어력%/생명력%,
        //   부옵 막기·방어·생명, 장신구 막기/생명/방어 조합·권능 반지·기존 장신구)를 "그 영웅의 생존 여유"가 최대가 되게 맞춰 보고,
        //   (가) 랭크 점수가 오르거나 (나) 랭크 점수 손실이 그 영웅의 딜 기여분 이내(상한 TankSupportMaxLossPct%)이면서
        //   그 영웅의 여유가 나아지고(사망 → 치명 넘김 → 최저 HP +TankSupportMinMarginGain%p 순) 다른 영웅의 사망·치명 넘김이
        //   늘지 않을 때 채택한다. (나)는 점수를 조금 내주는 유일한 단계다 — 시뮬은 기댓값 한 판이라 얇은 여유의 위험을 점수로 못 본다.
        //   채택하면 로테를 다시 탐색한다(무회귀). 주술사 세트·효과 적중·상태이상 반지도 후보다(SearchStatusRing 설명) —
        //   장비는 (탱커 장신구 기준 × 탱커 세트 전부) + (상태이상 반지 기준 × 주술사가 낀 세트)로 맞추고 장신구는 양쪽 후보를 다 대 본다.
        public bool SearchTankSupport { get; set; }
        public double TankSupportMaxSharePct { get; set; } = 3;
        public double TankSupportMaxLossPct { get; set; } = 1;
        public double TankSupportMinMarginGain { get; set; } = 10;
        // 점수를 내주는 채택은 여유가 실제로 얇을 때만(사망·치명 넘김이 있거나 최저 HP가 이 값 미만) —
        //   그 영웅 자신이 얇고 자신의 여유가 나아지거나, 팀(가장 얇은 영웅)이 얇고 팀의 여유가 나아질 때.
        //   2026-11-25 월요일: 리나(최저 HP 66%)의 탱커 장비는 리나 자신이 아니라 나타(27% → 87%)를 살린다(회복이 리나 스탯 비례).
        //   자기 여유만 보면 낭비로 보이고, 팀 여유를 안 보면 메인 딜러가 얇아진다.
        public double TankSupportThinHpPct { get; set; } = 50;

        // 상태이상 반지(후처리). 기본 OFF. 2026-11-25 유저 빌드의 비스킷 = 가시 반지(기본 공격 시 15% 2턴 출혈) + 세공 화상 + 주술사 4세트.
        //   주술사 4세트의 효과 적용 확률 +10은 상태이상 확률을 1.1배로 올린다(유저 확인, 곱연산) → 15% 반지가 16.5%.
        //   시뮬에서 반지 상태이상의 값 = 지속 피해(착용자 공격력 비례) + 「대상이 ○○ 상태」 조건·디버프 개수 비례 피증의 충족.
        //   후보 = 출혈(가시)·화상(샐러맨더)·중독(독사) 반지 둘 조합(본 반지 + 세공), 반지 하나 + 기존 옵션, 기존 반지 + 세공만 상태이상.
        //   이 단계는 장비는 그대로 두고 장신구만 바꿔 본다(전 영웅) — 랭크 점수가 오르고, 어느 영웅의 사망·치명 넘김도 늘지 않고,
        //   착용자의 최저 HP가 StatusRingMaxHpDrop%p 넘게 줄지 않을 때 채택. 장비까지 맞추는 것(주술사·효과 적중 부옵)은 탱커 전환 단계가 한다.
        public bool SearchStatusRing { get; set; }
        public double StatusRingMaxHpDrop { get; set; } = 3;

        // 공격력 순위 탐색(후처리). 기본 OFF. InGameBuffTargeting 전용.
        //   "공격력이 가장 높은 아군" 효과(비스킷 장비 강화·라이언 평타 쿨감 등)는 공격력 순위로 수령자가 갈린다.
        //   누가 1·2순위여야 하는지는 버프 가치·쿨감 누수·행동 순서가 얽혀 장비 그리디가 스스로 찾지 못한다
        //   (순위가 뒤집히는 문턱 전까지는 손해만 보인다). 이 트랙은
        //   (1) 순위를 강제(HighestAtkAllyOrder)한 채 로테를 재탐색해 "누가 1순위(·2순위)일 때 가장 높은가"를 훑고
        //   (2) 현재보다 높은 후보를 실제 장비로 실현한다 — 올릴 영웅은 공격력 쪽으로, 내릴 영웅은 공격력에서 빼는
        //       부옵 1티어 이동·부옵 교체·메인옵 교체 중 "순위 격차 1당 점수 손실"이 가장 작은 수를 반복
        //   (3) 강제를 풀고 정식 빔으로 재탐색해 랭크 점수가 오를 때만 채택한다(무회귀). 속공 부옵은 건드리지 않는다.
        public bool SearchAtkRank { get; set; }
        // 공격력 순위 (1)단계의 중복 생략 (2026-12-03, 시도 기록 8,700건 집계: 이 단계 평가의 40%가 앞 평가와 같은 결과, 28%가 현재 빌드와 같은 점수).
        //   현재 로테에 순위만 강제해 본 점수(서명)가 강제 없는 점수와 같으면 수령자가 지금과 같고, 앞서 탐색한 순서의 서명과 같으면
        //   그 순서와 수령자가 같다 → 로테 재탐색(1회 수 분)을 하지 않고 앞 결과를 그대로 쓴다. 엄밀한 동치는 아니다(다른 로테에서는
        //   수령자가 갈릴 수 있음) — AtkRankVerifySkip을 켜면 생략 대상도 실제로 탐색해 결과가 달랐는지 로그에 남긴다.
        public bool AtkRankSkipEquivalent { get; set; } = true;
        public bool AtkRankVerifySkip { get; set; }
        // 수령 자급 — 공격력 순위 (1)단계의 장비 고정 비교가 놓치는 수 (2026-12-08 유저 지적: "파이가 장비 강화를 받으면 샤오는 템에서
        //   치확·약확을 챙겨야지"). 지금 장비는 "지금 수령자" 전제로 짜여 있어서(버프의 약확 +54에 기댄 약확 20% 샤오), 수령자만 바꿔 보면
        //   버프를 잃은 영웅이 반쪽이 되어 항상 진다. 이 단계는 수령 순위를 강제한 채 수령 여부가 바뀌는 영웅(딜이 팀 점수의 3% 이상
        //   달라지는 영웅)의 부옵을 치확·약확·치피·공격력% 사이에서 다시 맞추고(티어 이동 + 없는 옵션은 칸 교체), 그 장비로 순서를 다시 찾은
        //   뒤에 현재 빌드와 비교한다. 이기면 (2)의 장비 조정(공격력 순위 실현)으로 넘긴다. AtkRankRefitMax = 다시 맞춰 볼 수령 순서 수.
        public bool AtkRankRefitGear { get; set; }
        public int AtkRankRefitMax { get; set; } = 4;
        // 판정 표본 수 — 0이면 기댓값 판(ScoreOnPlan)으로 비교(기존 동작). 1 이상이면 치명·약점·단일 타격 대상을 실제로 추첨한 판의
        //   평균(SampleMean)으로 수령 자급의 부옵 이동과 공격력 순위 단계의 채택을 판정한다. 일요일처럼 기댓값 판이 한쪽으로 치우치는
        //   요일용: 기댓값 판은 약점이 안 터진 타격이 친위대로 흩어지는 것을 이득(크리스 쿨 감소 → 아군 쿨 감소)으로 계산해서,
        //   약확을 버프에 기댄 빌드를 실제 판(추첨 평균 −197만)보다 높게 친다. 이때는 채택 후 기댓값 점수가 내려갈 수 있다.
        public int JudgeSamples { get; set; }
        // 부옵 다듬기 — 고점 경로의 마지막 단계. 앞 단계들이 장신구·세트·수령자·순서를 바꾸는 동안 부옵은 기본 탐색 때의 전제로 남는다
        //   (2026-12-09 일요일: 세인 치확 108% — 초과분 8%가 그대로 남았고, 치피로 2티어 옮기면 추첨 평균 +27만·하위 10%도 상승).
        //   딜 비중 5% 이상인 영웅의 부옵을 같은 부위 안에서 한 티어씩 옮겨 보고(치확·치피·공격력% 사이, 약확은 건드리지 않음)
        //   탐색 점수(ScoreOnPlan)가 가장 많이 오르는 이동을 채택한다. 채택 전 확인: 다른 추첨 시드의 추첨 평균(JudgeSamples×3판,
        //   기댓값 판정 요일은 192판)이 표본 판정 요일엔 올라야 하고, 기댓값 판정 요일엔 내려가지 않아야 한다 — 기댓값 판은 치확을 내려
        //   생기는 "안 터진 판"의 손해(처치 실패·버프 어긋남)를 못 보기 때문. 순서는 그대로 둔다.
        public bool SearchSubPolish { get; set; }

        // ── 탐색 경로 (2026-11-20 유저 방침) ──
        //   정석(Standard): 기본 탐색 + 로테 다듬기 + 공격 로테·생존 보강 + 순서 편집·생존 보강. 속공 순서·공격력 순위처럼 "템 옵션을 따로 손봐야"
        //                   성립하는 수(SearchAtkRank / SearchActionOrder / SearchSpeedLead)는 쓰지 않는다 — 따라 하기 쉬운 빌드.
        //   고점(Peak):     정석 + 공격력 순위 → 행동 순서 → 속공 선행 → (순서가 바뀌면) 순위·생존 재탐색. 유저 최고점 추격용.
        //   고점 파이프라인의 앞부분이 곧 정석이므로, 고점 탐색 한 번이면 OnStage(StandardStage) 시점의 결과가 정석 빌드다.
        public void ApplyRoute(SiegeSearchRoute route)
        {
            bool peak = route == SiegeSearchRoute.Peak;
            PolishRotation = true;
            SearchAggressiveSurvival = true;
            SearchEditSurvival = true;
            SearchTankSupport = true;
            SearchStatusRing = true;
            SearchAtkRank = peak;
            AtkRankRefitGear = peak;
            SearchSubPolish = peak;
            SearchActionOrder = peak;
            SearchSpeedLead = peak;
        }

        // 단계 콜백 — 후처리 단계가 하나 끝날 때마다 (단계 이름, 그 시점 결과)를 알린다. 결과 객체는 이후 단계가 계속 고쳐 쓰므로
        //   받는 쪽이 그 자리에서 필요한 값을 복사해야 한다(SiegeBuildStore.Capture). StandardStage = 정석 경로가 끝난 시점.
        public System.Action<string, SiegeOptimizerResult> OnStage { get; set; }
        public const string StandardStage = "정석";

        // 시도 콜백 — 탐색이 "완성된 후보 하나"(자리·장비 + 그 후보의 최고 로테)를 평가할 때마다 알린다. 채택되지 않고 버려지는
        //   후보도 전부 온다(도태된 시도 기록용 — SiegeTrialStore). 넘어오는 파티·장비는 탐색이 계속 고쳐 쓰는 공유 객체이므로
        //   받는 쪽이 그 자리에서 복사해야 한다. 탐색 결과에는 영향을 주지 않는다(읽기 전용 알림).
        public System.Action<SiegeTrialInfo> OnTrial { get; set; }

        // 좌표상승(기어↔로테/진형) 2패스 탐색. 기본 OFF(기존 1패스 동작·무회귀).
        //   ON이면 1패스(기어=프록시 레짐)로 진형·자리·빔로테를 찾은 뒤, 그 최종 레짐을 GearEval*에 피드백해
        //   기어를 재최적화하고 다시 탐색 → 기어 선정 레짐 = 최종 평가 레짐 정합(2단계 근사 함정 교정).
        //   딜러 메인옵을 사람이 ForcedMain으로 박지 않아도 시뮬이 스스로 찾게 하는 게 목적.
        //   조합탐색(Candidates) 시엔 GearEvalRotation HeroIndex 정합이 깨질 수 있어 고정팀(Candidates 없음)에서만 적용.
        public bool CoordinateAscentGear { get; set; }

        // 외부 시드 로테이션 — 빔 교차수분(crossPlans)에 추가로 투입할 (HeroIndex,Skill) 플랜들. 예: 다른 초월
        //   프로필(6↔12초월)의 빔 결과. 빔이 이 config에서 못 찾은 더 높은 로테를 교차평가로 회수(무회귀).
        //   HeroIndex는 동일 팀 순서 기준 — 고정팀에서만 의미.
        public List<List<RotationDecision>> SeedRotations { get; set; }

        // [버프 타게팅 강제] SiegeBattleConfig.HighestAtkAllyOrder / ~CdrOnly 를 탐색 내 모든 시뮬에 그대로 전달.
        //   인덱스는 FixedMembers+Candidates 순서 기준 — 고정팀(Candidates 없음)에서만 의미. null이면 기존 동작.
        public List<int> HighestAtkAllyOrder { get; set; }
        public bool HighestAtkAllyOverrideCdrOnly { get; set; }
        // [인게임 버프 타게팅] SiegeBattleConfig.InGameBuffTargeting을 탐색 내 모든 시뮬에 전달.
        public bool InGameBuffTargeting { get; set; }
        // [실험] SiegeBattleConfig.HighestAtkBuffGate를 탐색 내 모든 시뮬에 전달.
        public System.Func<int, string, string, System.Collections.Generic.IReadOnlyList<string>, bool> HighestAtkBuffGate { get; set; }
        // [진단] 아군 불사(SiegeBattleConfig.DiagAlliesImmortal) — 생존 제약 없는 순수 로테 품질 탐색 실험용.
        public bool DiagAlliesImmortal { get; set; }
        // [진단] 아군 치명·약점 항상 발동(SiegeBattleConfig.DiagForceCritWeak) — 운 상한 확인용.
        public bool DiagForceCritWeak { get; set; }
        // 턴제 디버프 덮어쓰기 규칙(SiegeBattleConfig 같은 이름) — 탐색 내 모든 시뮬에 전달.
        public bool DebuffOverwriteOnlyIfLower { get; set; } = true;
        public bool DebuffEqualValueRefreshes { get; set; }
        public bool SampleSingleTarget { get; set; } = true;   // [표본 모드] 단일 타격 대상 추첨(SiegeBattleConfig.SampleSingleTarget)
        // 부분 불사(SiegeBattleConfig.DiagImmortalAllies) — 생존 조합 단계가 내부에서 쓴다.
        public HashSet<string> DiagImmortalAllies { get; set; }
        // [표본 모드] 치명·약점 추첨 시드(SiegeBattleConfig.CritSampleSeed) — 한 판의 실제 점수. null이면 기댓값.
        public int? CritSampleSeed { get; set; }
        // [진단] 지정 턴에 아군 강제 치명(SiegeBattleConfig.DiagForceLethal).
        public List<(string Name, int Turn)> DiagForceLethal { get; set; }
        // 아군 스킬 쿨 안전 여유(초) — SiegeBattleConfig.AllyCooldownMargin 전달. 0이면 기존 동작.
        public double AllyCooldownMargin { get; set; }
        // [시간 모델·진단] 적 스킬 쿨을 시전 시작부터 카운트 — SiegeBattleConfig.EnemyCooldownFromCastStart 전달.
        public bool EnemyCooldownFromCastStart { get; set; }
        public bool EnemySkill1CooldownFromCastStart { get; set; } = true;   // 기본 = SiegeBattleConfig와 같음
    }

    /// <summary>탐색 중 평가된 후보 1건(SiegeOptimizerConfig.OnTrial). Team = 진형 번호 순, IsBackPosition = 그 후보의 자리.</summary>
    public class SiegeTrialInfo
    {
        public string Phase { get; set; }                    // 어느 탐색 단계에서 나온 후보인지 (기본 탐색 / 공격력 순위 / 행동 순서 …)
        public List<BattleCharacter> Team { get; set; }
        public string Formation { get; set; }
        public List<RotationDecision> Plan { get; set; }
        public SiegeBattleResult Result { get; set; }
    }

    /// <summary>탐색 경로 — SiegeOptimizerConfig.ApplyRoute 설명 참조.</summary>
    public enum SiegeSearchRoute { Standard, Peak }

    /// <summary>공성전 탐색 결과 (최고딜 팀 + 진형).</summary>
    public class SiegeOptimizerResult
    {
        public List<BattleCharacter> BestParty { get; set; } = new();
        public string BestFormation { get; set; }
        public double BestScore { get; set; }              // 보고용 실제 딜(TotalScore)
        public double BestRankScore { get; set; }          // 선택용 랭킹 점수(생존 페널티 반영). 비교는 이 값으로.
        public SiegeBattleResult BestResult { get; set; }
        public List<string> BestBackRow { get; set; } = new();   // 최적 후열 배치 영웅 이름
        internal int BestMask { get; set; }                       // 최적 후열 배치 비트마스크 (재적용용)
        internal List<Accessory> RingedAcc { get; set; }          // 생존반지 적용 후 장신구 구성(후보별 격리 평가용, team 공유라 원복 후 재적용)
        public List<RotationDecision> BestRotationPlan { get; set; } = new();   // 빔서치 최적 스킬 로테이션
        public double AutoRotationScore { get; set; }             // 자동 로테이션 점수 (빔서치 전, 비교용)
        public int EvaluatedCount { get; set; }     // 평가한 (조합 × 진형 × 자리) 수
        public List<string> GearLog { get; set; } = new();   // 자동 장착된 영웅별 메인옵/부옵 값 로그
        public List<SiegeEvalEntry> EvalLog { get; set; } = new();   // 탐색 중 평가한 (팀×진형)별 점수
    }

    /// <summary>탐색 평가 1건 (팀 조합 × 진형 → 점수).</summary>
    public class SiegeEvalEntry
    {
        public string Formation { get; set; }
        public List<string> Party { get; set; } = new();
        public List<string> BackRow { get; set; } = new();   // 후열 배치 영웅
        public double Score { get; set; }
        public Dictionary<int, double> RoundScore { get; set; } = new();
    }

    /// <summary>
    /// 공성전 탐색: 영웅 조합 전수탐색 × 아군 진형 3종(기본/밸런스/보호) 순회 × 공성전 시뮬 → 최고딜 팀.
    /// 후보가 5~8명이라 C(N,5)×3 수준이라 전수탐색이 현실적([[simulator-optimizer-plan]]).
    /// 장비는 입력 BattleCharacter 그대로 사용 — 장비 옵티마이저(영웅×진형 캐싱) 연동은 후속.
    /// </summary>
    public class SiegeOptimizer
    {
        private readonly SiegeBattleSimulator _sim = new(GearCompareSeed);   // 고정 시드 — 배치/진형 탐색 재현성

        // 시도 기록(OnTrial)용 — 지금 어느 탐색 단계인지. Optimize가 단계마다 바꾼다.
        private string _trialPhase = "기본 탐색";
        private void Trial(SiegeOptimizerConfig config, List<BattleCharacter> team, string formation,
            List<RotationDecision> plan, SiegeBattleResult r)
        {
            if (config.OnTrial == null || r == null || team == null) return;
            config.OnTrial(new SiegeTrialInfo { Phase = _trialPhase, Team = team, Formation = formation, Plan = plan, Result = r });
        }

        /// <summary>시도 기록용 재생 — 탐색과 같은 조건(시드 777)으로 한 번 돌리되 스킬 순서 실행 기록(Feasibility)을 남긴다.
        ///   party는 진형 번호 순, IsBackPosition이 맞춰져 있어야 한다. 점수는 단일 시드 값(N시드 평균 요일은 EvaluateBuild와 다를 수 있음).</summary>
        public static SiegeBattleResult ReplayWithCasts(SiegeOptimizerConfig config, List<BattleCharacter> party,
            string formation, List<RotationDecision> plan, bool leak = false)
        {
            var sc = BuildSimConfig(config, party, formation);
            sc.RotationPlan = plan;
            sc.RecordFeasibility = true;
            sc.RecordLeak = leak;   // 누수 장부(result.Leak)도 함께
            return new SiegeBattleSimulator(GearCompareSeed).Simulate(sc);
        }

        // 공성전 아군 순회 진형 (공격 진형 제외 — 기획)
        private static readonly string[] Formations = { "기본 진형", "밸런스 진형", "보호 진형" };

        /// <summary>
        /// 공성 탐색 진입점. 좌표상승 OFF면 1패스(OptimizeOnce) 그대로. ON이면 2패스:
        ///   1패스 결과(최종 진형·자리·빔로테)를 GearEval*에 피드백해 기어를 최종 레짐에서 재최적화하고 재탐색,
        ///   무회귀(IsBetterPick)로 더 나은 패스 채택. 공유 BattleCharacter 객체라 1패스 기어를 스냅샷해 복원한다.
        /// </summary>
        public SiegeOptimizerResult Optimize(SiegeOptimizerConfig config)
        {
            // 자동장착 대상(시작 시점 장비 미지정) — 생존 장비 후처리는 이 영웅들만 건드린다(유저 지정 장비 보존).
            var autoEquipped = config.AutoEquip
                ? config.FixedMembers.Concat(config.Candidates ?? new List<BattleCharacter>())
                    .Where(bc => bc != null && bc.Equipment == null).ToHashSet()
                : new HashSet<BattleCharacter>();
            _trialPhase = "기본 탐색";
            var res = OptimizeCore(config);
            if (config.AutoEquip && config.EnableSurvivalGear && res?.BestParty != null && res.BestParty.Count > 0)
                ApplySurvivalGear(config, res, autoEquipped);
            bool hasRes = res?.BestParty != null && res.BestParty.Count > 0;
            void Stage(string name) { if (hasRes) config.OnStage?.Invoke(name, res); }
            Stage("기본 탐색");
            if (config.PolishRotation && config.OptimizeRotation && hasRes && res.BestRotationPlan != null && res.BestRotationPlan.Count > 0)
            {
                for (int i = 0; i < res.BestParty.Count; i++)
                    res.BestParty[i].IsBackPosition = (res.BestMask & (1 << i)) != 0;
                var cur0 = ScoreOnPlan(config, res.BestParty, res.BestFormation, res.BestRotationPlan);
                var (pr, pp) = PolishPlan(config, res.BestParty, res.BestFormation, cur0, res.BestRotationPlan);
                if (IsBetterPick(pr.TotalScore, pr.RankScore, res.BestScore, res.BestRankScore))
                {
                    res.GearLog.Add($"[로테 다듬기] {res.BestScore:N0} → {pr.TotalScore:N0}");
                    res.BestScore = pr.TotalScore; res.BestRankScore = pr.RankScore; res.BestResult = pr; res.BestRotationPlan = pp;
                }
            }
            if (config.PolishRotation && config.OptimizeRotation) Stage("로테 다듬기");
            if (config.SearchTankSupport && config.AutoEquip && hasRes)
            {
                _trialPhase = "탱커 전환";
                ApplyTankSupport(config, res, autoEquipped);   // 생존 보강 단계들보다 먼저 — 버티는 지원 영웅을 깔고 공격 로테를 찾게 한다
                Stage("탱커 전환");
            }
            if (config.SearchStatusRing && config.AutoEquip && hasRes)
            {
                _trialPhase = "상태이상 반지";
                ApplyStatusRings(config, res, autoEquipped);
                Stage("상태이상 반지");
            }
            if (config.SearchAggressiveSurvival && config.AutoEquip && config.OptimizeRotation && hasRes)
            {
                _trialPhase = "공격 로테+생존 보강";
                ApplyAggressiveSurvival(config, res, autoEquipped);
                Stage("공격 로테+생존 보강");
            }
            if (config.SearchEditSurvival && config.AutoEquip && config.OptimizeRotation && hasRes)
            {
                _trialPhase = "순서 편집+생존 보강";
                ApplyEditSurvival(config, res, autoEquipped);
                Stage("순서 편집+생존 보강");
            }
            Stage(SiegeOptimizerConfig.StandardStage);   // ── 여기까지가 정석 경로. 아래는 고점 경로 전용(템 옵션을 따로 손보는 수) ──
            bool changed = false;
            bool rankOn = config.SearchAtkRank && config.AutoEquip && config.OptimizeRotation && hasRes;
            if (rankOn) { _trialPhase = "공격력 순위"; changed |= ApplyAtkRank(config, res, autoEquipped); Stage("공격력 순위"); }   // 순서 탐색 전에 — 쿨감 수령자가 맞아야 순서가 의미 있다
            bool orderChanged = false;
            if (config.SearchActionOrder && config.OptimizeRotation && hasRes)
            {
                _trialPhase = "행동 순서";
                orderChanged |= ApplyActionOrder(config, res);
                Stage("행동 순서");
            }
            if (config.AutoEquip && config.SearchSpeedLead && config.OptimizeRotation && hasRes)
            {
                _trialPhase = "속공 선행";
                orderChanged |= ApplySpeedLead(config, res, autoEquipped);   // 선행 영웅 × 나머지 순서를 함께 탐색
                Stage("속공 선행");
            }
            if (rankOn && orderChanged) { _trialPhase = "공격력 순위(순서 변경 후)"; changed |= ApplyAtkRank(config, res, autoEquipped); Stage("공격력 순위(순서 변경 후)"); }   // 순서가 바뀌면 1순위여야 할 영웅도 달라질 수 있다
            changed |= orderChanged;
            if (changed && config.SearchAggressiveSurvival && config.AutoEquip && config.OptimizeRotation)
            {
                _trialPhase = "생존 보강(순서 변경 후)";
                ApplyAggressiveSurvival(config, res, autoEquipped);     // 순서가 바뀌면 죽는 영웅도 달라진다
                Stage("생존 보강(순서 변경 후)");
            }
            if (changed && config.SearchEditSurvival && config.AutoEquip && config.OptimizeRotation)
            {
                _trialPhase = "순서 편집+생존 보강(고점)";
                ApplyEditSurvival(config, res, autoEquipped);           // 고점 단계가 장비·순서를 바꿨으면 편집 지형도 달라진다
                Stage("순서 편집+생존 보강(고점)");
            }
            if (changed && config.SearchTankSupport && config.AutoEquip)
            {
                _trialPhase = "탱커 전환(고점)";
                ApplyTankSupport(config, res, autoEquipped);            // 순서·장비가 바뀌면 지원 영웅의 여유도 달라진다
                Stage("탱커 전환(고점)");
            }
            if (changed && config.SearchStatusRing && config.AutoEquip)
            {
                _trialPhase = "상태이상 반지(고점)";
                ApplyStatusRings(config, res, autoEquipped);
                Stage("상태이상 반지(고점)");
            }
            if (config.SearchSubPolish && config.AutoEquip && hasRes)
            {
                _trialPhase = "부옵 다듬기";
                ApplySubPolish(config, res, autoEquipped);
                Stage("부옵 다듬기");
            }
            return res;
        }

        /// <summary>[도구용] 이미 완성된 빌드(파티 장비·자리·플랜)에 순서 편집 + 생존 보강 트랙만 돌린다 — 다시 탐색하지 않고
        ///   저장된 빌드를 새 단계로 손볼 때. party의 장비를 직접 고친다. 반환 = (결과, 플랜, 로그), 개선이 없으면 입력 그대로.</summary>
        public (SiegeBattleResult R, List<RotationDecision> Plan, List<string> Log) RunEditSurvival(SiegeOptimizerConfig config,
            List<BattleCharacter> party, string formation, List<RotationDecision> plan)
        {
            int mask = 0;
            for (int i = 0; i < party.Count; i++) if (party[i].IsBackPosition) mask |= 1 << i;
            var start = ScoreOnPlan(config, party, formation, plan);
            var best = new SiegeOptimizerResult
            {
                BestParty = party, BestFormation = formation, BestMask = mask, BestRotationPlan = plan,
                BestScore = start.TotalScore, BestRankScore = start.RankScore, BestResult = start,
            };
            _trialPhase = "순서 편집+생존 보강";
            ApplyEditSurvival(config, best, party.ToHashSet());
            return (best.BestResult, best.BestRotationPlan, best.GearLog);
        }

        /// <summary>[도구용] 이미 완성된 빌드에 탱커형 지원 전환 단계만 돌린다(다시 탐색하지 않음). party의 장비를 직접 고친다.
        ///   반환 = (결과, 플랜, 로그, 채택 여부). 채택이 없으면 입력 그대로.</summary>
        public (SiegeBattleResult R, List<RotationDecision> Plan, List<string> Log, bool Adopted) RunTankSupport(SiegeOptimizerConfig config,
            List<BattleCharacter> party, string formation, List<RotationDecision> plan)
        {
            int mask = 0;
            for (int i = 0; i < party.Count; i++) if (party[i].IsBackPosition) mask |= 1 << i;
            var start = ScoreOnPlan(config, party, formation, plan);
            var best = new SiegeOptimizerResult
            {
                BestParty = party, BestFormation = formation, BestMask = mask, BestRotationPlan = plan,
                BestScore = start.TotalScore, BestRankScore = start.RankScore, BestResult = start,
            };
            _trialPhase = "탱커 전환";
            bool any = config.SearchTankSupport && ApplyTankSupport(config, best, party.ToHashSet());
            if (config.SearchStatusRing)
            {
                _trialPhase = "상태이상 반지";
                any |= ApplyStatusRings(config, best, party.ToHashSet());
            }
            return (best.BestResult, best.BestRotationPlan, best.GearLog, any);
        }

        private static readonly string[] TankSets = { "수문장", "수호자", "성기사", "주술사" };
        // 지속 피해형 상태이상 반지(6성: 기본 공격 시 15% 2턴). 행동불가·즉사 반지는 공성 적(보스 취급)에 무효라 후보가 아니다.
        private static readonly string[] StatusRings = { "가시 반지", "샐러맨더의 반지", "독사 반지" };

        /// <summary>상태이상 반지 장신구 후보 — 둘 조합(본 반지 + 세공, 6성은 값이 같아 순서 무관), 반지 하나 + 스탯 세공(statSubs),
        ///   keepRing(권능 등 지켜야 할 본 반지)이 있으면 그 반지 + 세공만 상태이상.</summary>
        private static IEnumerable<Accessory> StatusRingAccessories(IEnumerable<string> statSubs, string keepRing = null)
        {
            for (int i = 0; i < StatusRings.Length; i++)
                for (int j = i + 1; j < StatusRings.Length; j++)
                    yield return new Accessory { Grade = 6, RingName = StatusRings[i], SubOption = StatusRings[j] };
            foreach (var ring in StatusRings)
                foreach (var o in statSubs.Where(o => !string.IsNullOrEmpty(o) && o != "없음").Distinct())
                    yield return new Accessory { Grade = 6, RingName = ring, SubOption = o };
            if (!string.IsNullOrEmpty(keepRing))
                foreach (var ring in StatusRings)
                    yield return new Accessory { Grade = 6, RingName = keepRing, SubOption = ring };
        }

        private static string AccText(Accessory a) => a == null ? "없음"
            : $"{(string.IsNullOrEmpty(a.RingName) ? a.MainOption : a.RingName)} / {(string.IsNullOrEmpty(a.SubOption) ? "-" : a.SubOption)}";

        /// <summary>
        /// 상태이상 반지 트랙 — SiegeOptimizerConfig.SearchStatusRing 설명 참조. 장비는 그대로, 장신구만 바꿔 본다.
        /// </summary>
        private bool ApplyStatusRings(SiegeOptimizerConfig config, SiegeOptimizerResult best, HashSet<BattleCharacter> autoEquipped)
        {
            if (best?.BestParty == null || autoEquipped == null || autoEquipped.Count == 0) return false;
            var party = best.BestParty;
            string formation = best.BestFormation;
            for (int i = 0; i < party.Count; i++)
                party[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;
            SiegeBattleResult Sim() => ScoreOnPlan(config, party, formation, best.BestRotationPlan);
            static SiegeCharacterResult Of(SiegeBattleResult r, BattleCharacter b) =>
                r.CharacterResults.FirstOrDefault(c => c.CharacterName == b.Character.Name);
            (int Died, int Saves, double MinHp) Margin(SiegeBattleResult r, BattleCharacter b)
            {
                var c = Of(r, b);
                return (DeathSeeds(r, b.Character.Name) > 0 ? 1 : 0, c?.LethalSaves ?? 0, c?.MinHpPct ?? 100);
            }

            bool any = false;
            foreach (var bc in party.Where(p => p.Character != null && p.Equipment?.Accessory != null && autoEquipped.Contains(p)).ToList())
            {
                var cur = Sim();
                var orig = bc.Equipment.Accessory;
                var m0 = Margin(cur, bc);
                // 스탯 세공 후보 = 지금 장신구가 갖고 있는 옵션(메인·부). 지금 반지가 본 반지(권능·토벌 등)면 그 반지 + 세공 상태이상도 본다.
                var statSubs = new[] { orig.SubOption, string.IsNullOrEmpty(orig.RingName) ? orig.MainOption : null }
                    .Where(o => !string.IsNullOrEmpty(o) && !AccessoryDb.Effects.ContainsKey(o)).ToList();
                Accessory pick = null; SiegeBattleResult pickR = null; int tried = 0;
                foreach (var acc in StatusRingAccessories(statSubs, StatusRings.Contains(orig.RingName) ? null : orig.RingName))
                {
                    bc.Equipment.Accessory = acc;
                    var r = Sim(); tried++;
                    var refR = pickR ?? cur;
                    if (!IsBetterPick(r.TotalScore, r.RankScore, refR.TotalScore, refR.RankScore)) continue;
                    var m = Margin(r, bc);
                    if (m.MinHp < m0.MinHp - config.StatusRingMaxHpDrop) continue;
                    bool othersOk = party.Where(p => p.Character != null).All(p =>
                    {
                        var a = Margin(cur, p); var b = Margin(r, p);
                        return b.Died <= a.Died && b.Saves <= a.Saves;
                    });
                    if (!othersOk) continue;
                    pick = acc; pickR = r;
                }
                if (pick == null) { bc.Equipment.Accessory = orig; continue; }
                bc.Equipment.Accessory = pick;
                Trial(config, party, formation, best.BestRotationPlan, pickR);
                any = true;
                var m1 = Margin(pickR, bc);
                best.GearLog.Add($"[{bc.Character.Name}] 상태이상 반지 채택: {AccText(orig)} → {AccText(pick)} · 팀점수 {cur.TotalScore:N0} → {pickR.TotalScore:N0} ({pickR.TotalScore - cur.TotalScore:+#,0;-#,0})"
                    + $" · 최저 HP {m0.MinHp:F0}% → {m1.MinHp:F0}% · 후보 {tried}개");
                best.BestScore = pickR.TotalScore; best.BestRankScore = pickR.RankScore; best.BestResult = pickR;
            }
            if (any) best.RingedAcc = party.Select(b => b.Equipment?.Accessory).ToList();
            else best.GearLog.Add("[상태이상 반지] 채택 없음 — 장신구만 바꿔서는 점수가 오르는 영웅이 없습니다.");
            return any;
        }

        /// <summary>탱커 장신구 후보 — 막기·생명력·방어력 두 개 조합(6성, 메인·부 값이 같아 순서 무관), 권능 반지 + 그 셋 중 하나, 기존 장신구.
        ///   withStatus면 상태이상 반지 후보(둘 조합 / 반지 + 막기·생명력·방어력·효과적중 / 권능 + 세공 상태이상)도 낸다.</summary>
        private static IEnumerable<Accessory> TankAccessories(Accessory orig, bool withStatus)
        {
            var opts = new[] { "막기%", "생명력%", "방어력%" };
            for (int i = 0; i < opts.Length; i++)
                for (int j = i + 1; j < opts.Length; j++)
                    yield return new Accessory { Grade = 6, MainOption = opts[i], SubOption = opts[j] };
            foreach (var o in opts)
                yield return new Accessory { Grade = 6, SubOption = o, RingName = "권능의 반지" };
            if (withStatus)
                foreach (var a in StatusRingAccessories(opts.Append("효과적중%"), "권능의 반지")) yield return a;
            if (orig != null) yield return orig;
        }

        /// <summary>
        /// 탱커형 지원 전환 트랙 — SiegeOptimizerConfig.SearchTankSupport 설명 참조.
        /// </summary>
        private bool ApplyTankSupport(SiegeOptimizerConfig config, SiegeOptimizerResult best, HashSet<BattleCharacter> autoEquipped)
        {
            var boss = ResolveBoss(config.SiegeStage);
            if (boss == null || best?.BestParty == null || autoEquipped == null || autoEquipped.Count == 0) return false;
            var party = best.BestParty;
            string formation = best.BestFormation;
            for (int i = 0; i < party.Count; i++)
                party[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();

            SiegeBattleResult Sim() => ScoreOnPlan(config, party, formation, best.BestRotationPlan);
            static SiegeCharacterResult Of(SiegeBattleResult r, BattleCharacter b) =>
                r.CharacterResults.FirstOrDefault(c => c.CharacterName == b.Character.Name);
            // 생존 여유 = (사망 여부, 치명 넘김 횟수, 피격 직후 최저 HP%) — 앞의 것부터 비교
            (int Died, int Saves, double MinHp) Margin(SiegeBattleResult r, BattleCharacter b)
            {
                var c = Of(r, b);
                return (DeathSeeds(r, b.Character.Name) > 0 ? 1 : 0, c?.LethalSaves ?? 0, c?.MinHpPct ?? 100);
            }
            static string M((int Died, int Saves, double MinHp) m) =>
                m.Died > 0 ? "사망" : $"최저 HP {m.MinHp:F0}%" + (m.Saves > 0 ? $"·치명 넘김 {m.Saves}회" : "");
            // 팀 여유 = (사망 영웅 수, 치명 넘김 합, 가장 낮은 최저 HP%)
            (int Died, int Saves, double MinHp) TeamMargin(SiegeBattleResult r)
            {
                var ms = party.Where(p => p.Character != null).Select(p => Margin(r, p)).ToList();
                return (ms.Sum(m => m.Died), ms.Sum(m => m.Saves), ms.Min(m => m.MinHp));
            }

            var start = Sim();
            var targets = party.Where(p => p.Character != null && p.Equipment != null && autoEquipped.Contains(p)
                    && (!IsDealer(p) || !IsEffectiveDealer(p, config.SiegeStage))
                    && (Of(start, p)?.DamageShare ?? 100) <= config.TankSupportMaxSharePct).ToList();
            if (targets.Count == 0)
            {
                best.GearLog.Add($"[탱커 전환] 대상 없음 — 딜 기여 {config.TankSupportMaxSharePct:0.#}% 이하인 지원형·방어형 영웅이 없습니다.");
                return false;
            }

            var optimizer = new EquipmentOptimizer();
            var gc = new GearConstraints
            {
                WeaponMains = new[] { "방어력%", "생명력%" },
                ArmorMains = new[] { "막기확률%", "받피감%", "방어력%", "생명력%" },
                SubOptions = new[] { "막기확률%", "방어력%", "생명력%", "방어력", "생명력" },
            };
            // 상태이상 반지를 낄 때의 장비 제약 — 효과 적중(무기 메인·부옵)이 반지 확률을 올린다.
            var gcStatus = new GearConstraints
            {
                WeaponMains = new[] { "방어력%", "생명력%", "효과적중%" },
                ArmorMains = gc.ArmorMains,
                SubOptions = new[] { "막기확률%", "방어력%", "생명력%", "방어력", "생명력", "효과적중%" },
            };
            bool any = false;
            foreach (var bc in targets)
            {
                var cur = Sim();
                var me = Of(cur, bc);
                if (me == null) continue;
                var m0 = Margin(cur, bc);
                var origEq = bc.Equipment;
                double rank0 = System.Math.Max(1, cur.RankScore);
                int evals = 0;
                // 장비 맞춤 점수 = 그 영웅의 생존 여유(사망 > 치명 넘김 > 최저 HP%) + 팀 랭크 점수 변화(1% = 최저 HP 10%p).
                //   팀 점수 항은 탱커 장비가 다른 곳을 건드리는 경우를 잡는다 — 공격력 순위(「공격력 최고 아군」 버프 수령자)·방어력 비례 딜 등.
                double Score(EquipmentLoadout lo)
                {
                    evals++;
                    bc.Equipment = lo;
                    var r = Sim();
                    var m = Margin(r, bc);
                    return System.Math.Max(0, 10000 - 3000 * m.Died - 1000 * System.Math.Min(m.Saves, 3) + 10 * m.MinHp
                        + 10000 * (r.RankScore / rank0 - 1));
                }

                var solo = SoloConfig(config, boss, bc);
                var baseAcc = new Accessory { Grade = 6, MainOption = "막기%", SubOption = "생명력%" };
                EquipmentLoadout pick = null; double pickS = -1; string pickSet = null;
                // 상태이상 반지 기준 장신구 = 지금 장비에서 가장 점수가 높은 반지 둘 조합
                Accessory statusBase = null;
                if (config.SearchStatusRing)
                {
                    double sbS = -1;
                    var keepAcc = origEq.Accessory;
                    for (int i = 0; i < StatusRings.Length; i++)
                        for (int j = i + 1; j < StatusRings.Length; j++)
                        {
                            var a = new Accessory { Grade = 6, RingName = StatusRings[i], SubOption = StatusRings[j] };
                            origEq.Accessory = a;
                            double sc = Score(origEq);
                            if (sc > sbS) { sbS = sc; statusBase = a; }
                        }
                    origEq.Accessory = keepAcc;
                }
                foreach (var set in EquipmentOptimizer.BuildSetCombos(TankSets))
                {
                    bool shaman = set.Description != null && set.Description.Contains("주술사");
                    // 주술사가 낀 세트는 상태이상 반지를 낀 채로도 맞춰 본다(효과 적중·효과 적용 확률은 반지가 있어야 값이 있다)
                    var bases = new List<(Accessory Acc, GearConstraints Gc)> { (baseAcc, gc) };
                    if (shaman && statusBase != null) bases.Add((statusBase, gcStatus));
                    foreach (var (bAcc, bGc) in bases)
                    {
                        var lo = optimizer.OptimizeMainsSubsFixedAccessory(bc, solo, 0, set, bGc, Score, bAcc);
                        if (lo == null) continue;
                        var bestAcc = lo.Accessory; double bestS = Score(lo);
                        foreach (var acc in TankAccessories(origEq.Accessory, config.SearchStatusRing))
                        {
                            lo.Accessory = acc;
                            double sc = Score(lo);
                            if (sc > bestS) { bestS = sc; bestAcc = acc; }
                        }
                        lo.Accessory = bestAcc;
                        if (bestS > pickS) { pickS = bestS; pick = lo; pickSet = set.Description; }
                    }
                }
                if (pick == null) { bc.Equipment = origEq; continue; }

                bc.Equipment = pick;
                var r1 = Sim();
                var m1 = Margin(r1, bc);
                Trial(config, party, formation, best.BestRotationPlan, r1);
                double allow = System.Math.Min(me.TotalDamage, cur.TotalScore * config.TankSupportMaxLossPct / 100.0) + 1;
                bool better = IsBetterPick(r1.TotalScore, r1.RankScore, cur.TotalScore, cur.RankScore);
                bool safer = m1.Died < m0.Died
                    || (m1.Died == m0.Died && (m1.Saves < m0.Saves
                        || (m1.Saves == m0.Saves && m1.MinHp >= m0.MinHp + config.TankSupportMinMarginGain)));
                bool heroThin = m0.Died > 0 || m0.Saves > 0 || m0.MinHp < config.TankSupportThinHpPct;
                var t0 = TeamMargin(cur); var t1 = TeamMargin(r1);
                bool teamThin = t0.Died > 0 || t0.Saves > 0 || t0.MinHp < config.TankSupportThinHpPct;
                bool teamSafer = t1.Died < t0.Died
                    || (t1.Died == t0.Died && (t1.Saves < t0.Saves
                        || (t1.Saves == t0.Saves && t1.MinHp >= t0.MinHp + config.TankSupportMinMarginGain)));
                bool thin = heroThin || teamThin;
                safer = (heroThin && safer) || (teamThin && teamSafer);
                bool othersOk = party.Where(p => p != bc && p.Character != null).All(p =>
                {
                    var a = Margin(cur, p); var b = Margin(r1, p);
                    return b.Died <= a.Died && b.Saves <= a.Saves;
                });
                string desc = $"{pickSet} · {M(m0)} → {M(m1)} · 팀 최저 {M(t0)} → {M(t1)} · 팀점수 {cur.TotalScore:N0} → {r1.TotalScore:N0} ({r1.TotalScore - cur.TotalScore:+#,0;-#,0})"
                    + $" · 그 영웅 딜 {me.TotalDamage:N0}({me.DamageShare:F1}%) · 평가 {evals:N0}회";
                if (!(better || (thin && safer && othersOk && r1.RankScore >= cur.RankScore - allow)))
                {
                    bc.Equipment = origEq;
                    string why = !thin ? $"그 영웅도 팀도 여유가 넉넉함(최저 HP {config.TankSupportThinHpPct:0.#}% 이상) — 점수를 내주지 않음"
                        : !safer ? "생존 여유가 나아지지 않음"
                        : !othersOk ? "다른 영웅의 사망·치명 넘김이 늘어남"
                        : $"점수 손실이 허용 폭({allow:N0})을 넘음";
                    best.GearLog.Add($"[{bc.Character.Name}] 탱커 전환 미채택({why}): {desc}");
                    continue;
                }
                any = true;
                best.BestScore = r1.TotalScore; best.BestRankScore = r1.RankScore; best.BestResult = r1;
                best.GearLog.Add($"[{bc.Character.Name}] 탱커 전환 채택{(better ? "" : "(점수를 내주고 여유를 삼)")}: {desc} — 아래가 최종 장비");
                best.GearLog.Add(FormatGear(bc));
            }

            if (!any) return false;
            best.RingedAcc = party.Select(b => b.Equipment?.Accessory).ToList();
            // 버티는 지원 영웅을 깔고 로테를 다시 탐색(무회귀) — 자기 플랜도 후보라 퇴보 없음.
            if (config.OptimizeRotation && best.BestRotationPlan != null && best.BestRotationPlan.Count > 0)
            {
                double before = best.BestScore;
                var (fr, fp) = SearchRotationFor(config, party, formation, config.RotationBeamWidth, new[] { best.BestRotationPlan });
                if (fr != null && IsBetterPick(fr.TotalScore, fr.RankScore, best.BestScore, best.BestRankScore))
                {
                    best.BestScore = fr.TotalScore; best.BestRankScore = fr.RankScore; best.BestResult = fr; best.BestRotationPlan = fp;
                    best.GearLog.Add($"[탱커 전환] 로테 재탐색: {before:N0} → {fr.TotalScore:N0}");
                }
            }
            best.GearLog.Add($"[탱커 전환] 합계: {start.TotalScore:N0} → {best.BestScore:N0} (랭크 {best.BestRankScore:N0}) ({clock.Elapsed.TotalMinutes:F1}분)");
            return true;
        }

        /// <summary>
        /// 순서 편집 + 생존 보강 트랙 — SiegeOptimizerConfig.SearchEditSurvival 설명 참조.
        /// </summary>
        private bool ApplyEditSurvival(SiegeOptimizerConfig config, SiegeOptimizerResult best, HashSet<BattleCharacter> autoEquipped)
        {
            if (best.BestRotationPlan == null || best.BestRotationPlan.Count == 0) return false;
            var party = best.BestParty;
            string formation = best.BestFormation;
            for (int i = 0; i < party.Count; i++)
                party[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double startScore = best.BestScore;
            bool any = false;

            for (int round = 1; round <= System.Math.Max(1, config.EditSurvivalRounds); round++)
            {
                var plan = best.BestRotationPlan;
                var cur = ScoreOnPlan(config, party, formation, plan);
                int steps = ReplayWithCasts(config, party, formation, plan).Feasibility?
                    .Where(f => f.Reached).Select(f => f.StepIndex).Distinct().Count() ?? plan.Count;
                if (steps <= 0) steps = plan.Count;
                string Label(int i) => i < plan.Count ? $"#{i} {SiegeCounterfactual.CastName(plan[i], party)}" : $"#{i}";
                var runs = SiegeCounterfactual.SingleEdits(plan, steps, party)
                    .Select(e => (E: e, R: ScoreOnPlan(config, party, formation, e.Plan))).ToList();

                SiegeBattleResult pickR = null; List<RotationDecision> pickPlan = null; string pickDesc = null;
                List<EquipmentLoadout> pickEq = null; List<Accessory> pickAcc = null; List<string> pickLog = null;

                // (가) 장비 그대로 랭크 점수가 오르는 편집 — 로테 다듬기가 보지 않는 수(이동·끼움·빼기·먼 맞바꿈)까지
                foreach (var x in runs)
                    if (IsBetterPick(x.R.TotalScore, x.R.RankScore, cur.TotalScore, cur.RankScore)
                        && (pickR == null || IsBetterPick(x.R.TotalScore, x.R.RankScore, pickR.TotalScore, pickR.RankScore)))
                    { pickR = x.R; pickPlan = x.E.Plan; pickDesc = SiegeCounterfactual.Describe(x.E, party, Label); }

                // (나) 실제 점수는 오르는데 사망으로 랭크에서 진 편집 → 그 순서를 고정하고 생존 반지·생존 장비를 다시 맞춘다
                var cands = runs.Where(x => x.R.TotalScore > cur.TotalScore && !IsBetterPick(x.R.TotalScore, x.R.RankScore, cur.TotalScore, cur.RankScore))
                    .GroupBy(x => (System.Math.Round(x.R.TotalScore), System.Math.Round(x.R.RankScore))).Select(g => g.First())
                    .OrderByDescending(x => x.R.TotalScore).Take(System.Math.Max(0, config.EditSurvivalCandidates)).ToList();
                foreach (var cd in cands)
                {
                    var eqSnap = party.Select(b => b.Equipment).ToList();
                    var accSnap = party.Select(b => b.Equipment?.Accessory).ToList();
                    var tmp = new SiegeOptimizerResult
                    {
                        BestParty = party, BestFormation = formation, BestMask = best.BestMask, BestRotationPlan = cd.E.Plan,
                        BestScore = cd.R.TotalScore, BestRankScore = cd.R.RankScore, BestResult = cd.R,
                    };
                    bool opt = config.OptimizeRotation;
                    config.OptimizeRotation = false;   // 순서 고정 — 생존 장비 채택 뒤의 빔 재탐색을 끈다(다듬기는 채택 후 한 번)
                    try
                    {
                        if (config.EnableSurvivalRings) ApplySurvivalRings(config, tmp);
                        ApplySurvivalGear(config, tmp, autoEquipped);
                    }
                    finally { config.OptimizeRotation = opt; }
                    var r = ScoreOnPlan(config, party, formation, cd.E.Plan);
                    Trial(config, party, formation, cd.E.Plan, r);
                    if (IsBetterPick(r.TotalScore, r.RankScore, cur.TotalScore, cur.RankScore)
                        && (pickR == null || IsBetterPick(r.TotalScore, r.RankScore, pickR.TotalScore, pickR.RankScore)))
                    {
                        pickR = r; pickPlan = cd.E.Plan;
                        pickDesc = SiegeCounterfactual.Describe(cd.E, party, Label) + $" (편집만 {cd.R.TotalScore:N0}·랭크 {cd.R.RankScore:N0}) + 생존 재보강";
                        pickEq = party.Select(b => b.Equipment).ToList();
                        pickAcc = party.Select(b => b.Equipment?.Accessory).ToList();
                        pickLog = tmp.GearLog.ToList();
                    }
                    for (int i = 0; i < party.Count; i++)
                    {
                        party[i].Equipment = eqSnap[i];
                        if (party[i].Equipment != null) party[i].Equipment.Accessory = accSnap[i];
                    }
                }

                if (pickR == null)
                {
                    best.GearLog.Add($"[순서 편집+생존 보강] {round}회차: 편집 {runs.Count}개 · 생존 재보강 후보 {cands.Count}개 — 더 나은 것 없음 ({clock.Elapsed.TotalMinutes:F1}분)");
                    break;
                }
                if (pickEq != null)
                {
                    for (int i = 0; i < party.Count; i++)
                    {
                        party[i].Equipment = pickEq[i];
                        if (party[i].Equipment != null) party[i].Equipment.Accessory = pickAcc[i];
                    }
                    best.RingedAcc = party.Select(b => b.Equipment?.Accessory).ToList();
                    best.GearLog.AddRange(pickLog);
                }
                else Trial(config, party, formation, pickPlan, pickR);
                best.GearLog.Add($"[순서 편집+생존 보강] {round}회차 채택: {pickDesc} — {cur.TotalScore:N0}(랭크 {cur.RankScore:N0}) → {pickR.TotalScore:N0}(랭크 {pickR.RankScore:N0}) · 편집 {runs.Count}개 · 재보강 후보 {cands.Count}개 ({clock.Elapsed.TotalMinutes:F1}분)");
                best.BestRotationPlan = pickPlan; best.BestScore = pickR.TotalScore; best.BestRankScore = pickR.RankScore; best.BestResult = pickR;
                any = true;
            }

            if (any && config.PolishRotation)
            {
                var (pr, pp) = PolishPlan(config, party, formation, best.BestResult, best.BestRotationPlan);
                if (IsBetterPick(pr.TotalScore, pr.RankScore, best.BestScore, best.BestRankScore))
                {
                    best.GearLog.Add($"[순서 편집+생존 보강] 다듬기: {best.BestScore:N0} → {pr.TotalScore:N0}");
                    best.BestScore = pr.TotalScore; best.BestRankScore = pr.RankScore; best.BestResult = pr; best.BestRotationPlan = pp;
                }
            }
            if (any) best.GearLog.Add($"[순서 편집+생존 보강] 합계: {startScore:N0} → {best.BestScore:N0} ({clock.Elapsed.TotalMinutes:F1}분)");
            return any;
        }

        /// <summary>
        /// 생존 조합 단계 — "아군이 죽지 않는다고 놓고 찾은 빌드(딜 천장)"에서 출발해 실제 조건의 빌드로 내려온다.
        ///   기존 생존 보강은 실제 조건에서 죽는 영웅을 한 명씩 살려 보고 그때마다 점수가 올라야 채택한다 — 여러 명이 함께 죽는
        ///   순서에서는 한 명을 살려도 점수가 안 올라 멈춘다(2026-11-24 토요일: 불사 순서 17.22M → 보강 11.85M·사망 3).
        ///   여기선 반대로 간다: 전원 불사에서 시작해 한 명씩 "죽을 수 있게" 풀고, 풀 때마다 그 한 명의 문제만 푼다
        ///   (생존 반지 → 생존 장비 → 스킬 순서 재탐색, 그리고 필요 없어진 생존 수단 덜어내기). 남은 영웅은 아직 불사라
        ///   한 번에 제약 하나만 늘어난다. 다음에 풀 영웅은 후보를 전부 시도해 결과가 가장 좋은 쪽을 고른다.
        ///   party = 불사 빌드의 장비·자리(진형 번호 순, IsBackPosition 설정됨), plan = 불사 빌드의 스킬 순서.
        ///   party의 장비를 직접 고친다. 반환 = (실제 조건의 결과, 스킬 순서, 로그).
        /// </summary>
        public (SiegeBattleResult R, List<RotationDecision> Plan, List<string> Log) RelaxImmortality(SiegeOptimizerConfig config,
            List<BattleCharacter> party, string formation, List<RotationDecision> plan)
        {
            int mask = 0;
            for (int i = 0; i < party.Count; i++) if (party[i].IsBackPosition) mask |= 1 << i;
            var log = new List<string>();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // 딜 장비(불사 기준) — 덜어내기에서 되돌릴 기준
            var dmgGear = party.Select(b => (Eq: b.Equipment, Acc: b.Equipment?.Accessory)).ToList();
            bool keepAll = config.DiagAlliesImmortal; var keepSet = config.DiagImmortalAllies;
            bool keepOpt = config.OptimizeRotation;
            _trialPhase = "생존 조합";

            List<(EquipmentLoadout Eq, Accessory Acc)> Snap() => party.Select(b => (b.Equipment, b.Equipment?.Accessory)).ToList();
            void Restore(List<(EquipmentLoadout Eq, Accessory Acc)> g)
            {
                for (int i = 0; i < party.Count; i++)
                {
                    party[i].Equipment = g[i].Eq;
                    if (g[i].Eq != null) g[i].Eq.Accessory = g[i].Acc;
                }
            }

            // 현재 불사 집합에서의 한 번 풀이: 죽는 영웅에 생존 반지·장비 → 스킬 순서 재탐색 → (필요 없는 생존 수단 덜어내기)
            (SiegeBattleResult R, List<RotationDecision> Plan, List<string> Steps) Solve(List<RotationDecision> startPlan)
            {
                var steps = new List<string>();
                var tmp = new SiegeOptimizerResult { BestParty = party, BestFormation = formation, BestMask = mask, BestRotationPlan = startPlan };
                var r0 = ScoreOnPlan(config, party, formation, startPlan);
                tmp.BestScore = r0.TotalScore; tmp.BestRankScore = r0.RankScore; tmp.BestResult = r0;
                for (int pass = 0; pass < 2; pass++)
                {
                    if ((tmp.BestResult.Deaths?.Count ?? 0) > 0)
                    {
                        int mark = tmp.GearLog.Count;
                        config.OptimizeRotation = false;
                        try
                        {
                            if (config.EnableSurvivalRings) ApplySurvivalRings(config, tmp);
                            ApplySurvivalGear(config, tmp, party.ToHashSet());
                        }
                        finally { config.OptimizeRotation = keepOpt; }
                        steps.AddRange(tmp.GearLog.Skip(mark).Where(l => l.StartsWith("[")));
                        var rr = ScoreOnPlan(config, party, formation, tmp.BestRotationPlan);
                        tmp.BestScore = rr.TotalScore; tmp.BestRankScore = rr.RankScore; tmp.BestResult = rr;
                    }
                    var (fr, fp) = SearchRotationFor(config, party, formation, config.RotationBeamWidth, new[] { tmp.BestRotationPlan, startPlan });
                    if (fr != null && IsBetterPick(fr.TotalScore, fr.RankScore, tmp.BestScore, tmp.BestRankScore))
                    { tmp.BestScore = fr.TotalScore; tmp.BestRankScore = fr.RankScore; tmp.BestResult = fr; tmp.BestRotationPlan = fp; }
                    if ((tmp.BestResult.Deaths?.Count ?? 0) == 0) break;
                }
                // 덜어내기: 딜 장비와 달라진 영웅의 반지·장비를 되돌려 보고 오르면 채택
                for (bool changed = true; changed;)
                {
                    changed = false;
                    for (int i = 0; i < party.Count; i++)
                    {
                        var b = party[i];
                        if (b.Equipment == null) continue;
                        var curEq = b.Equipment; var curAcc = curEq.Accessory;
                        if (!ReferenceEquals(curAcc, dmgGear[i].Acc))
                        {
                            curEq.Accessory = dmgGear[i].Acc;
                            var r = ScoreOnPlan(config, party, formation, tmp.BestRotationPlan);
                            if (IsBetterPick(r.TotalScore, r.RankScore, tmp.BestScore, tmp.BestRankScore))
                            {
                                steps.Add($"[{b.Character.Name}] 생존 반지 덜어냄: {tmp.BestScore:N0} → {r.TotalScore:N0}");
                                tmp.BestScore = r.TotalScore; tmp.BestRankScore = r.RankScore; tmp.BestResult = r; changed = true; curAcc = dmgGear[i].Acc;
                            }
                            else curEq.Accessory = curAcc;
                        }
                        if (!ReferenceEquals(curEq, dmgGear[i].Eq))
                        {
                            var origEq = dmgGear[i].Eq; var origAcc = origEq.Accessory;
                            origEq.Accessory = curAcc; b.Equipment = origEq;
                            var r = ScoreOnPlan(config, party, formation, tmp.BestRotationPlan);
                            if (IsBetterPick(r.TotalScore, r.RankScore, tmp.BestScore, tmp.BestRankScore))
                            {
                                steps.Add($"[{b.Character.Name}] 생존 장비 덜어냄: {tmp.BestScore:N0} → {r.TotalScore:N0}");
                                tmp.BestScore = r.TotalScore; tmp.BestRankScore = r.RankScore; tmp.BestResult = r; changed = true;
                            }
                            else { b.Equipment = curEq; origEq.Accessory = origAcc; }
                        }
                    }
                }
                return (tmp.BestResult, tmp.BestRotationPlan, steps);
            }

            var immortal = party.Select(b => b.Character.Name).ToHashSet();
            var curPlan = plan;
            SiegeBattleResult curR = null;
            try
            {
                config.DiagAlliesImmortal = false;
                config.DiagImmortalAllies = new HashSet<string>(immortal);
                var start = ScoreOnPlan(config, party, formation, curPlan);
                log.Add($"[생존 조합] 시작(전원 불사): {start.TotalScore:N0}");
                while (immortal.Count > 0)
                {
                    string pickName = null; SiegeBattleResult pickR = null; List<RotationDecision> pickPlan = null;
                    List<(EquipmentLoadout Eq, Accessory Acc)> pickGear = null; List<string> pickSteps = null;
                    var summary = new List<string>();
                    foreach (string name in immortal.ToList())
                    {
                        var snap = Snap();
                        config.DiagImmortalAllies = new HashSet<string>(immortal.Where(n => n != name));
                        var (r, p, steps) = Solve(curPlan);
                        summary.Add($"{name} {r.TotalScore:N0}(사망 {r.Deaths?.Count ?? 0})");
                        if (pickR == null || IsBetterPick(r.TotalScore, r.RankScore, pickR.TotalScore, pickR.RankScore))
                        { pickName = name; pickR = r; pickPlan = p; pickGear = Snap(); pickSteps = steps; }
                        Restore(snap);
                    }
                    Restore(pickGear);
                    immortal.Remove(pickName);
                    curPlan = pickPlan; curR = pickR;
                    log.Add($"[생존 조합] {party.Count - immortal.Count}번째로 푼 영웅: {pickName} → {pickR.TotalScore:N0} (랭크 {pickR.RankScore:N0}, 사망 {pickR.Deaths?.Count ?? 0})"
                        + $" · 후보: {string.Join(" / ", summary)} · 남은 불사 {(immortal.Count == 0 ? "없음" : string.Join("·", immortal))} ({clock.Elapsed.TotalMinutes:F1}분)");
                    foreach (var st in pickSteps) log.Add("    " + st);
                }
                // 전원 필멸에서 한 번 더 풀이(무회귀)
                config.DiagImmortalAllies = null;
                var snapF = Snap();
                var (fr2, fp2, fsteps) = Solve(curPlan);
                var chk = ScoreOnPlan(config, party, formation, curPlan);
                if (curR != null && !IsBetterPick(fr2.TotalScore, fr2.RankScore, curR.TotalScore, curR.RankScore)) Restore(snapF);
                else { curR = fr2; curPlan = fp2; foreach (var st in fsteps) log.Add("    " + st); }
                curR = ScoreOnPlan(config, party, formation, curPlan);
                log.Add($"[생존 조합] 결과(실제 조건): {curR.TotalScore:N0} (랭크 {curR.RankScore:N0}, 사망 {curR.Deaths?.Count ?? 0}) ({clock.Elapsed.TotalMinutes:F1}분)");
            }
            finally
            {
                config.DiagAlliesImmortal = keepAll; config.DiagImmortalAllies = keepSet; config.OptimizeRotation = keepOpt;
            }
            return (curR, curPlan, log);
        }

        /// <summary>
        /// 공격 로테 + 생존 보강 트랙 — SiegeOptimizerConfig.SearchAggressiveSurvival 설명 참조.
        /// </summary>
        private bool ApplyAggressiveSurvival(SiegeOptimizerConfig config, SiegeOptimizerResult best, HashSet<BattleCharacter> autoEquipped)
        {
            if (config.AllyDeathPenalty <= 0) return false;
            var party = best.BestParty;
            for (int i = 0; i < party.Count; i++)
                party[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;

            // (1) 페널티 없이 최대 딜 로테
            double pen = config.AllyDeathPenalty;
            config.AllyDeathPenalty = 0;
            List<RotationDecision> rawPlan;
            try { (_, rawPlan) = SearchRotationFor(config, party, best.BestFormation, config.RotationBeamWidth, new[] { best.BestRotationPlan }); }
            finally { config.AllyDeathPenalty = pen; }
            if (rawPlan == null || rawPlan.Count == 0) return false;
            var withPen = ScoreOnPlan(config, party, best.BestFormation, rawPlan);

            // (2) 그 로테를 기준으로 생존 보강 (장비·반지는 공유 객체라 스냅샷 후 실패 시 복원)
            var eqSnap = party.Select(b => b.Equipment).ToList();
            var accSnap = party.Select(b => b.Equipment?.Accessory).ToList();
            var saved = (Score: best.BestScore, Rank: best.BestRankScore, Res: best.BestResult, Plan: best.BestRotationPlan, Ringed: best.RingedAcc);
            int logMark = best.GearLog.Count;
            best.BestRotationPlan = rawPlan; best.BestScore = withPen.TotalScore; best.BestRankScore = withPen.RankScore; best.BestResult = withPen;
            if (withPen.Deaths != null && withPen.Deaths.Count > 0)
            {
                if (config.EnableSurvivalRings) ApplySurvivalRings(config, best);
                ApplySurvivalGear(config, best, autoEquipped);
            }
            // (3) 페널티를 되살려 다시 탐색·다듬기
            var (fr, fp) = SearchRotationFor(config, party, best.BestFormation, config.RotationBeamWidth,
                new[] { best.BestRotationPlan, rawPlan, saved.Plan });
            if (fr != null && IsBetterPick(fr.TotalScore, fr.RankScore, best.BestScore, best.BestRankScore))
            { best.BestScore = fr.TotalScore; best.BestRankScore = fr.RankScore; best.BestResult = fr; best.BestRotationPlan = fp; }

            if (IsBetterPick(best.BestScore, best.BestRankScore, saved.Score, saved.Rank))
            {
                best.RingedAcc = party.Select(b => b.Equipment?.Accessory).ToList();
                best.GearLog.Add($"[공격 로테+생존 보강] 채택: {saved.Score:N0}(랭크 {saved.Rank:N0}) → {best.BestScore:N0}(랭크 {best.BestRankScore:N0})"
                    + $" — 페널티 없는 로테 {withPen.TotalScore:N0}·사망 {withPen.Deaths?.Count ?? 0}에서 출발");
                return true;
            }
            for (int i = 0; i < party.Count; i++)
            {
                party[i].Equipment = eqSnap[i];
                if (party[i].Equipment != null) party[i].Equipment.Accessory = accSnap[i];
            }
            if (best.GearLog.Count > logMark) best.GearLog.RemoveRange(logMark, best.GearLog.Count - logMark);
            best.GearLog.Add($"[공격 로테+생존 보강] 미채택: 시도 결과 {best.BestScore:N0}(랭크 {best.BestRankScore:N0}) ≤ 현재 {saved.Score:N0}(랭크 {saved.Rank:N0})");
            best.BestScore = saved.Score; best.BestRankScore = saved.Rank; best.BestResult = saved.Res; best.BestRotationPlan = saved.Plan; best.RingedAcc = saved.Ringed;
            return false;
        }

        /// <summary>파티에 "공격력 최고 아군" 대상 효과가 있으면 그 최대 대상 수(쿨감형 = 1), 없으면 0.</summary>
        private static int AtkRankTargetCount(List<BattleCharacter> party)
        {
            int n = 0;
            foreach (var bc in party)
                foreach (var sk in bc.Character?.Skills ?? Enumerable.Empty<Skill>())
                {
                    if (sk.IsAwakenOnly && !bc.IsAwakened) continue;
                    var effs = sk.GetLevelData(bc.IsSkillEnhanced, bc.IsAwakened)?.Effects;
                    if (effs == null) continue;
                    foreach (var e in effs)
                    {
                        if (e.TargetSelector == Models.Effects.TargetSelector.HighestAtkAlly)
                            n = Math.Max(n, Math.Max(1, sk.GetTranscendBonus(bc.TranscendLevel)?.TargetCountOverride ?? e.TargetCount));
                        else if (e.Target == Models.Effects.EffectTarget.SelfAndHighestAtkAlly)
                            n = Math.Max(n, 1);
                    }
                }
            return n;
        }

        /// <summary>현재 장비 기준 아군 스탯 공격력(진형 보너스·펫 포함) — 인게임 "공격력 최고 아군" 순위의 바탕값.</summary>
        private static Dictionary<BattleCharacter, double> AllyAtks(SiegeOptimizerConfig config, SiegeOptimizerResult best,
            List<BattleCharacter> party)
        {
            var bcfg = new BattleConfig
            {
                AllyParty = party, AllyPet = config.AllyPet, PetStar = config.PetStar, PetEnhance = config.PetEnhance,
                PetOptionAtkRate = config.PetOptionAtkRate, FormationName = best.BestFormation,
            };
            var bsim = new BattleSimulator();
            return party.ToDictionary(b => b, b => bsim.InitializeCharacterState(bcfg, b, party.IndexOf(b)).FinalAtk);
        }

        /// <summary>공격력 순위 탐색 — SiegeOptimizerConfig.SearchAtkRank 설명 참조.</summary>
        private bool ApplyAtkRank(SiegeOptimizerConfig config, SiegeOptimizerResult best, HashSet<BattleCharacter> autoEquipped)
        {
            if (!config.InGameBuffTargeting || config.HighestAtkAllyOrder != null) return false;
            var party = best.BestParty;
            int buffTargets = AtkRankTargetCount(party);
            if (buffTargets <= 0) return false;
            for (int i = 0; i < party.Count; i++)
                party[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;
            string formation = best.BestFormation;
            int wScreen = config.PolishRotation ? Math.Max(4, config.RotationBeamWidth * 2 / 5) : Math.Max(6, config.RotationBeamWidth * 2 / 3);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            const string SPD = "속공";
            string[] atkStats = { "공격력%", "공격력" };

            string Nm(int i) => party[i].Character?.Name;
            string OrderStr(List<int> o) => string.Join(">", o.Select(Nm));
            string AtkStr(Dictionary<BattleCharacter, double> a) =>
                string.Join(" > ", party.OrderByDescending(b => a[b]).Select(b => $"{b.Character?.Name} {a[b]:N0}"));
            (SiegeBattleResult R, List<RotationDecision> Plan) ForcedSearch(List<int> order, int width, IEnumerable<List<RotationDecision>> extra)
            {
                config.HighestAtkAllyOrder = order;
                try { return SearchRotationFor(config, party, formation, width, extra); }
                finally { config.HighestAtkAllyOrder = null; }
            }
            SiegeBattleResult ForcedScore(List<int> order, List<RotationDecision> plan)
            {
                config.HighestAtkAllyOrder = order;
                try { return ScoreOnPlan(config, party, formation, plan); }
                finally { config.HighestAtkAllyOrder = null; }
            }

            // (1) 순위 강제 탐색: 1순위 후보 5명 → 상위 2명에 대해 2순위까지(대상 2명 이상인 버프가 있을 때만).
            var cands = new List<(List<int> Order, SiegeBattleResult R, List<RotationDecision> Plan)>();
            // 중복 생략 — AtkRankSkipEquivalent 설명 참조. 서명 = 현재 로테에 순위만 강제한 점수.
            bool skipOn = config.AtkRankSkipEquivalent, verifySkip = config.AtkRankVerifySkip;
            var freeNow0 = skipOn ? ScoreOnPlan(config, party, formation, best.BestRotationPlan) : null;
            var sigSeen = new Dictionary<(double, double), int>();
            int skipSame = 0, skipDup = 0, verifyDiff = 0;
            void TryForced(List<int> o, IEnumerable<List<RotationDecision>> extra)
            {
                (double, double) sig = default;
                int dupOf = -1; bool same = false;
                if (skipOn && freeNow0 != null)
                {
                    var fs = ForcedScore(o, best.BestRotationPlan);
                    sig = (fs.RankScore, fs.TotalScore);
                    if (sig == (freeNow0.RankScore, freeNow0.TotalScore)) same = true;
                    else if (sigSeen.TryGetValue(sig, out int ci)) dupOf = ci;
                    if (same) skipSame++; else if (dupOf >= 0) skipDup++;
                    if (!verifySkip)
                    {
                        if (same) return;                                                       // 수령자가 지금과 같다 — 현재 빌드 그대로
                        if (dupOf >= 0) { cands.Add((o, cands[dupOf].R, cands[dupOf].Plan)); return; }   // 앞 순서와 같다 — 결과 재사용
                    }
                }
                var (r, p) = ForcedSearch(o, wScreen, extra);
                if (r == null) return;
                if (verifySkip && (same || dupOf >= 0))
                {
                    double expect = same ? best.BestRankScore : cands[dupOf].R.RankScore;
                    if (Math.Abs(r.RankScore - expect) > 0.5)
                    {
                        verifyDiff++;
                        best.GearLog.Add($"[공격력 순위·검증] {OrderStr(o)} 생략 대상({(same ? "현재와 같음" : "앞 순서 " + OrderStr(cands[dupOf].Order) + "와 같음")})인데 탐색 결과가 다름: 예상 {expect:N0} → 실제 {r.RankScore:N0} ({r.RankScore - expect:+#,0;-#,0})");
                    }
                }
                cands.Add((o, r, p));
                if (skipOn && !same && dupOf < 0) sigSeen[sig] = cands.Count - 1;
            }
            for (int a = 0; a < party.Count; a++)
                TryForced(new List<int> { a }, new[] { best.BestRotationPlan });
            if (buffTargets >= 2)
                foreach (var top in cands.OrderByDescending(c => c.R.RankScore).ThenByDescending(c => c.R.TotalScore).Take(2).ToList())
                    for (int b = 0; b < party.Count; b++)
                    {
                        if (b == top.Order[0]) continue;
                        TryForced(new List<int> { top.Order[0], b }, new[] { best.BestRotationPlan, top.Plan });
                    }
            if (skipOn && (skipSame + skipDup) > 0)
                best.GearLog.Add($"[공격력 순위] 같은 수령자 {(verifySkip ? "검증" : "생략")}: 현재와 같음 {skipSame}건 · 앞 순서와 같음 {skipDup}건"
                    + (verifySkip ? $" · 탐색 결과가 달랐던 것 {verifyDiff}건" : ""));
            var atk0 = AllyAtks(config, best, party);
            best.GearLog.Add($"[공격력 순위] 현재 {AtkStr(atk0)} (팀점수 {best.BestScore:N0}) — 순위 강제 시: "
                + string.Join(" / ", cands.OrderByDescending(c => c.R.RankScore).Select(c => $"{OrderStr(c.Order)} {c.R.TotalScore:N0}")));

            // (2) 현재보다 높은 후보를 장비로 실현.
            var movable = party.Where(b => autoEquipped.Contains(b) && b.Equipment != null).ToList();
            static List<(string Main, List<(string Stat, int Tier)> Subs)> SnapGear(BattleCharacter bc) =>
                bc.Equipment.GetEquipments().Select(e => (e.MainStatName, e.SubSlots.Select(x => (x.StatName, x.Tier)).ToList())).ToList();
            static void PutGear(BattleCharacter bc, List<(string Main, List<(string Stat, int Tier)> Subs)> snap)
            {
                var eq = bc.Equipment.GetEquipments().ToList();
                for (int e = 0; e < eq.Count; e++)
                {
                    eq[e].MainStatName = snap[e].Main;
                    for (int x = 0; x < eq[e].SubSlots.Count; x++)
                    { eq[e].SubSlots[x].StatName = snap[e].Subs[x].Stat; eq[e].SubSlots[x].Tier = snap[e].Subs[x].Tier; }
                }
            }
            var origGear = movable.ToDictionary(b => b, SnapGear);
            void RestoreAll() { foreach (var b in movable) PutGear(b, origGear[b]); }

            // 판정 점수 — JudgeSamples > 0이면 추첨 판 평균, 아니면 기댓값 판의 랭크 점수. order = 강제할 수령 순위(null = 강제 없음).
            //   confirm = 채택 직전 확인용(다른 추첨 시드·3배 표본) — 후보 수십 개 중 최고를 고르면 잡음이 좋게 나온 쪽이 뽑히기 쉽다.
            int jn = Math.Max(0, config.JudgeSamples);
            string jName = jn > 0 ? $"추첨 평균({jn}판)" : "기댓값";
            double Judge(List<int> order, List<RotationDecision> plan, bool confirm = false)
            {
                config.HighestAtkAllyOrder = order;
                try
                {
                    return jn > 0 ? SampleMean(config, party, formation, plan, confirm ? jn * 3 : jn, confirm ? 500_000 : 0)
                                  : ScoreOnPlan(config, party, formation, plan).RankScore;
                }
                finally { config.HighestAtkAllyOrder = null; }
            }
            double judgeNow = double.NaN;

            // (1b) 수령 자급 — AtkRankRefitGear 설명 참조.
            var refits = new List<(List<int> Order, SiegeBattleResult R, List<RotationDecision> Plan,
                Dictionary<BattleCharacter, List<(string Main, List<(string Stat, int Tier)> Subs)>> Gear, List<string> Steps, double J)>();
            if (config.AtkRankRefitGear && movable.Count > 0 && cands.Count > 0)
            {
                string[] refitStats = { "치명타확률%", "약점공격확률%", "치명타피해%", "공격력%" };
                string[] donorStats = { "치명타확률%", "약점공격확률%", "치명타피해%", "공격력%", "공격력" };   // 생존 부옵·속공은 건드리지 않는다
                // 한 영웅의 부옵 수: (가) 같은 부위 안 티어 이동 (나) 도착 옵션이 없는 부위는 칸을 바꿔 넣기(+ 다른 칸에서 끌어오기).
                IEnumerable<(string Key, string Desc, Action Do, Action Undo)> RefitMoves(BattleCharacter b)
                {
                    var gc = GetGearConstraints(b, config.SiegeStage, config.UnconstrainedGear);
                    string hero = b.Character.Name;
                    foreach (var e in b.Equipment.GetEquipments())
                    {
                        var pool = e.SubSlots.Where(x => donorStats.Contains(x.StatName)).ToList();
                        foreach (string T in refitStats)
                        {
                            var to = pool.FirstOrDefault(x => x.StatName == T);
                            if (to != null)
                            {
                                foreach (var from in pool.Where(x => x != to && x.Tier > 1))
                                {
                                    int mx = Math.Min(from.Tier - 1, 6 - to.Tier);
                                    if (mx <= 0) continue;
                                    foreach (int n in (jn > 0 ? new[] { mx, Math.Min(2, mx) } : new[] { 1, mx }).Distinct())
                                    {
                                        int k = n; var f = from; var t = to;
                                        yield return ($"{hero}|{f.StatName}{f.Tier}>{T}{t.Tier}|{k}", $"{hero} {e.Name} 부옵 {f.StatName}→{T} {k}티어",
                                            () => { f.Tier -= k; t.Tier += k; }, () => { f.Tier += k; t.Tier -= k; });
                                    }
                                }
                                continue;
                            }
                            if (gc?.SubOptions != null && !gc.SubOptions.Contains(T)) continue;
                            foreach (var x in pool)
                            {
                                string old = x.StatName; var xs = x; string tt = T;
                                yield return ($"{hero}|ren|{old}{xs.Tier}>{tt}", $"{hero} {e.Name} 부옵 {old}({xs.Tier}티어)→{tt}",
                                    () => xs.StatName = tt, () => xs.StatName = old);
                                foreach (var from in pool.Where(y => y != xs && y.Tier > 1))
                                {
                                    int k = Math.Min(from.Tier - 1, 6 - xs.Tier);
                                    if (k <= 0) continue;
                                    var f = from;
                                    yield return ($"{hero}|ren|{old}{xs.Tier}>{tt}|{f.StatName}{f.Tier}|{k}",
                                        $"{hero} {e.Name} 부옵 {old}({xs.Tier}티어)→{tt}, {f.StatName}→{tt} {k}티어",
                                        () => { xs.StatName = tt; f.Tier -= k; xs.Tier += k; }, () => { xs.StatName = old; f.Tier += k; xs.Tier -= k; });
                                }
                            }
                        }
                    }
                }
                // 판정 점수가 가장 많이 오르는 수를 하나씩 채택(추첨 평균이면 확인 표본을 통과한 것만). 더 오르지 않으면 멈춘다.
                double Climb(List<int> order, List<RotationDecision> plan, List<BattleCharacter> focus, double cur, List<string> steps)
                {
                    for (int round = 0; round < 24; round++)
                    {
                        var seen = new HashSet<string>();
                        var scored = new List<(double J, string Desc, Action Do, Action Undo)>();
                        double need = cur + (jn > 0 ? Math.Abs(cur) * 0.002 : 0.5);
                        foreach (var mv in focus.SelectMany(RefitMoves).ToList())
                        {
                            if (!seen.Add(mv.Key)) continue;
                            mv.Do();
                            double j = Judge(order, plan);
                            mv.Undo();
                            if (j > need) scored.Add((j, mv.Desc, mv.Do, mv.Undo));
                        }
                        if (scored.Count == 0) break;
                        bool took = false;
                        double c0 = jn > 0 ? Judge(order, plan, true) : 0;
                        foreach (var s in scored.OrderByDescending(x => x.J).Take(jn > 0 ? 3 : 1))
                        {
                            s.Do();
                            if (jn > 0 && Judge(order, plan, true) <= c0 * 1.0005) { s.Undo(); continue; }
                            steps.Add($"{s.Desc} ({cur:N0} → {s.J:N0})");
                            cur = s.J; took = true;
                            break;
                        }
                        if (!took) break;
                    }
                    return cur;
                }

                var freeBase = ScoreOnPlan(config, party, formation, best.BestRotationPlan);
                judgeNow = Judge(null, best.BestRotationPlan);
                double teamTot = Math.Max(1, freeBase.TotalScore);
                double DmgOf(SiegeBattleResult r, BattleCharacter b) =>
                    r?.CharacterResults?.FirstOrDefault(x => x.CharacterName == b.Character?.Name)?.TotalDamage ?? 0;
                // 다시 맞춰 볼 순서 = 수령자가 지금과 다른 것(같은 수령자는 한 번만), 장비 고정 강제 점수가 높은 순으로 AtkRankRefitMax개.
                var sigs = new HashSet<(double, double)> { (freeBase.RankScore, freeBase.TotalScore) };
                var todo = new List<(List<int> Order, List<RotationDecision> Plan, SiegeBattleResult Base)>();
                foreach (var c in cands.OrderByDescending(c => c.R.RankScore).ThenByDescending(c => c.R.TotalScore))
                {
                    if (todo.Count >= config.AtkRankRefitMax) break;
                    var fb = ForcedScore(c.Order, best.BestRotationPlan);
                    if (!sigs.Add((fb.RankScore, fb.TotalScore))) continue;
                    todo.Add((c.Order, c.Plan, fb));
                }
                foreach (var c in todo)
                {
                    RestoreAll();
                    var focus = movable.Where(b => Math.Abs(DmgOf(c.Base, b) - DmgOf(freeBase, b)) >= teamTot * 0.03).ToList();
                    if (focus.Count == 0) focus = movable.Where(b => c.Order.Contains(party.IndexOf(b))).ToList();
                    if (focus.Count == 0) continue;
                    var rclock = System.Diagnostics.Stopwatch.StartNew();
                    var plan = c.Plan;
                    double j0 = Judge(c.Order, plan), cur = j0;
                    var steps = new List<string>();
                    for (int pass = 0; pass < 2; pass++)
                    {
                        int had = steps.Count;
                        cur = Climb(c.Order, plan, focus, cur, steps);
                        if (steps.Count == had) break;
                        var (r2, p2) = ForcedSearch(c.Order, wScreen, new[] { plan, best.BestRotationPlan });   // 바뀐 장비에 맞는 순서
                        if (r2 == null || p2 == null) break;
                        double j2 = Judge(c.Order, p2);
                        if (j2 <= cur) break;
                        steps.Add($"순서 재탐색 ({cur:N0} → {j2:N0})");
                        cur = j2; plan = p2;
                    }
                    var rr = ForcedScore(c.Order, plan);
                    bool wins = steps.Count > 0 && cur > judgeNow + Math.Max(1, Math.Abs(judgeNow) * 0.001);
                    best.GearLog.Add($"[수령 자급] {OrderStr(c.Order)} (대상 {string.Join("·", focus.Select(b => b.Character.Name))}): {jName} 장비 고정 {j0:N0} → 다시 맞춘 뒤 {cur:N0}"
                        + $" · 현재 빌드 {judgeNow:N0} · 기댓값 {rr.TotalScore:N0} — {(steps.Count == 0 ? "오르는 수 없음" : wins ? "현재보다 높음 → 장비 조정으로" : "현재보다 낮음")} ({rclock.Elapsed.TotalMinutes:F1}분)");
                    foreach (var s in steps) best.GearLog.Add($"  [수령 자급] {s}");
                    if (wins) refits.Add((c.Order, rr, plan, movable.ToDictionary(b => b, SnapGear), steps, cur));
                }
                RestoreAll();
            }

            // 순위 위반량(부족분 합): 강제 순서의 마지막 영웅은 나머지 전원보다, 그 앞 영웅은 "뒤 영웅이 도달해야 할 값"보다
            //   m 이상 높아야 한다. 뒤 영웅의 목표치를 기준으로 삼아야 동률(예: 1순위 후보 = 순서 밖 영웅)에서 막히지 않는다 —
            //   인접 쌍의 현재 차이만 보면 "2순위를 올리면 1순위를 넘고, 1순위만 올리는 수는 위반이 안 줄어" 한 수씩으로는 못 푼다.
            double Viol(Dictionary<BattleCharacter, double> a, List<int> order, double m)
            {
                double v = 0, floor = double.NegativeInfinity;
                double lastAtk = a[party[order[order.Count - 1]]];
                for (int i = 0; i < party.Count; i++)
                    if (!order.Contains(i))
                    {
                        v += Math.Max(0, a[party[i]] + m - lastAtk);
                        floor = Math.Max(floor, a[party[i]]);
                    }
                double need = Math.Max(lastAtk, floor + m) + m;   // 마지막 영웅이 조건을 채웠을 때의 값 + m
                for (int i = order.Count - 2; i >= 0; i--)
                {
                    double cur = a[party[order[i]]];
                    v += Math.Max(0, need - cur);
                    need = Math.Max(cur, need) + m;
                }
                return v;
            }
            // 한 영웅의 공격력을 올리는(dir>0)/내리는(dir<0) 장비 수 — 효과가 같은 수는 Key로 한 번만.
            IEnumerable<(string Key, string Desc, Action Do, Action Undo)> Moves(BattleCharacter b, int dir)
            {
                var gc = GetGearConstraints(b, config.SiegeStage, config.UnconstrainedGear);
                string hero = b.Character.Name;
                foreach (var e in b.Equipment.GetEquipments())
                {
                    string m0 = e.MainStatName;
                    var avail = EquipmentDb.MainStatDb.AvailableOptions.TryGetValue(e.Slot ?? "", out var av) ? av : new string[0];
                    var mains = ((e.Slot == "무기" ? gc?.WeaponMains : gc?.ArmorMains) ?? new string[0]).Where(avail.Contains).ToArray();
                    if (dir < 0 && m0 == "공격력%")
                        foreach (var alt in mains.Where(x => !atkStats.Contains(x)))
                            yield return ($"{hero}|main|{e.Slot}|{alt}", $"{hero} {e.Name} 메인 공격력%→{alt}", () => e.MainStatName = alt, () => e.MainStatName = m0);
                    if (dir > 0 && m0 != "공격력%" && mains.Contains("공격력%"))
                        yield return ($"{hero}|main|{e.Slot}|{m0}→공", $"{hero} {e.Name} 메인 {m0}→공격력%", () => e.MainStatName = "공격력%", () => e.MainStatName = m0);

                    var slots = e.SubSlots.Where(x => !string.IsNullOrEmpty(x.StatName) && x.StatName != SPD).ToList();
                    var names = e.SubSlots.Select(x => x.StatName).ToHashSet();
                    foreach (var a in slots.Where(x => atkStats.Contains(x.StatName)))
                        foreach (var n in slots.Where(x => !atkStats.Contains(x.StatName)))
                        {
                            if (dir < 0 && a.Tier > 1 && n.Tier < 6)
                                yield return ($"{hero}|sub|{a.StatName}→{n.StatName}", $"{hero} {e.Name} 부옵 {a.StatName}→{n.StatName} 1티어",
                                    () => { a.Tier--; n.Tier++; }, () => { a.Tier++; n.Tier--; });
                            if (dir > 0 && n.Tier > 1 && a.Tier < 6)
                                yield return ($"{hero}|sub|{n.StatName}→{a.StatName}", $"{hero} {e.Name} 부옵 {n.StatName}→{a.StatName} 1티어",
                                    () => { n.Tier--; a.Tier++; }, () => { n.Tier++; a.Tier--; });
                        }
                    if (dir < 0)
                        foreach (var a in slots.Where(x => atkStats.Contains(x.StatName)))
                            foreach (var nn in (gc?.SubOptions ?? new string[0]).Concat(new[] { "생명력%", "방어력%" }).Distinct()
                                         .Where(x => !atkStats.Contains(x) && x != SPD && !names.Contains(x)))
                            {
                                string old = a.StatName;
                                yield return ($"{hero}|ren|{old}{a.Tier}→{nn}", $"{hero} {e.Name} 부옵 {old}({a.Tier}티어)→{nn}", () => a.StatName = nn, () => a.StatName = old);
                            }
                    if (dir > 0)
                        foreach (var n in slots.Where(x => !atkStats.Contains(x.StatName)))
                            foreach (var nn in atkStats.Where(x => !names.Contains(x)))
                            {
                                string old = n.StatName;
                                yield return ($"{hero}|ren|{old}{n.Tier}→{nn}", $"{hero} {e.Name} 부옵 {old}({n.Tier}티어)→{nn}", () => n.StatName = nn, () => n.StatName = old);
                            }
                }
            }

            var trials = new List<(List<int> Order, Dictionary<BattleCharacter, List<(string Main, List<(string Stat, int Tier)> Subs)>> Gear,
                List<string> Steps, SiegeBattleResult R, List<RotationDecision> Plan, bool Refit)>();
            // 실현할 후보 = 수령 자급으로 현재를 넘은 것(다시 맞춘 장비에서 출발, 상위 2개) + 장비 고정으로도 현재보다 높은 것(기존).
            var work = refits.OrderByDescending(x => x.J).Take(2)
                .Select(x => (x.Order, x.R, x.Plan, Base: x.Gear, Steps0: x.Steps, Refit: true))
                .Concat(cands.Where(c => IsBetterPick(c.R.TotalScore, c.R.RankScore, best.BestScore, best.BestRankScore))
                    .OrderByDescending(c => c.R.RankScore).ThenByDescending(c => c.R.TotalScore)
                    .Select(c => (c.Order, c.R, c.Plan, Base: (Dictionary<BattleCharacter, List<(string Main, List<(string Stat, int Tier)> Subs)>>)null,
                        Steps0: (List<string>)null, Refit: false)))
                .ToList();
            int attempted = 0, plainTrials = 0;
            foreach (var c in work)
            {
                if (!c.Refit)
                {
                    if (attempted >= 4 || plainTrials >= 2) break;
                    attempted++;
                }
                if (c.Base != null) foreach (var b in movable) PutGear(b, c.Base[b]);
                var steps = new List<string>(c.Steps0 ?? new List<string>());
                bool ok = true, realized = false;
                // 여유 단계별 (장비, 수 개수, 강제 없는 점수) — 강제 때 점수가 안 나와도 그중 가장 높은 단계를 쓴다.
                var stages = new List<(Dictionary<BattleCharacter, List<(string Main, List<(string Stat, int Tier)> Subs)>> Gear, int StepCount, double Free, double Margin)>();
                // [수령자 일치] 순위 조건(Viol = 강제 순서의 영웅이 나머지 전원보다 높아야 함)은 충분조건일 뿐이다.
                //   예: 강제 1순위 후보가 실제로는 2위여도, 1위가 쿨감 시전자 본인(자신 제외 최고 아군에게 줌)이고 버프가 상위 2명 대상이면
                //   수령자는 강제 때와 똑같다. 시뮬은 결정적이므로 "강제 없이 같은 로테가 강제 때와 같은 점수"면 수령자가 같은 것이다.
                //   (2026-11-23: 토요일 메타 팀에서 '레이첼 강제 +80만'이 '라이언보다 공격력이 높아야 한다'는 조건 때문에 실현 불가로 버려짐)
                double sameFree = 0;
                bool SameAsForced()
                {
                    double forcedNow = ForcedScore(c.Order, c.Plan).RankScore;
                    var freeNow = ScoreOnPlan(config, party, formation, c.Plan);
                    sameFree = freeNow.RankScore;
                    return freeNow.RankScore >= forcedNow * 0.999;
                }
                // 여유(공격력)를 넓혀 가며: 스탯 순위가 맞아도 전투 중 공격력 감소·버프로 순위가 뒤집힐 수 있다.
                foreach (double margin in new[] { 1.0, 60.0, 150.0 })
                {
                    bool early = false;
                    for (int step = 0; step < 20; step++)
                    {
                        var a = AllyAtks(config, best, party);
                        double v0 = Viol(a, c.Order, margin);
                        if (v0 <= 0) break;
                        if (SameAsForced()) { early = true; break; }
                        double s0 = ForcedScore(c.Order, c.Plan).RankScore;
                        (string Key, string Desc, Action Do, Action Undo) pick = default;
                        double pickEff = double.PositiveInfinity, pickV = v0;
                        var seen = new HashSet<string>();
                        var moves = new List<(string Key, string Desc, Action Do, Action Undo)>();
                        foreach (var b in movable)
                        {
                            int idx = party.IndexOf(b);
                            if (c.Order.Contains(idx)) moves.AddRange(Moves(b, +1));
                            if (idx != c.Order[0]) moves.AddRange(Moves(b, -1));
                        }
                        foreach (var mv in moves)
                        {
                            if (!seen.Add(mv.Key)) continue;
                            mv.Do();
                            double v = Viol(AllyAtks(config, best, party), c.Order, margin);
                            if (v < v0 - 0.5)
                            {
                                double s = ForcedScore(c.Order, c.Plan).RankScore;
                                double eff = (s0 - s) / (v0 - v);   // 순위 격차 1을 줄이는 데 드는 점수 손실 (음수 = 이득)
                                if (eff < pickEff) { pickEff = eff; pick = mv; pickV = v; }
                            }
                            mv.Undo();
                        }
                        if (pick.Do == null) { ok = false; break; }
                        pick.Do();
                        steps.Add($"{pick.Desc} (격차 {v0:N0}→{pickV:N0})");
                    }
                    if (!early && (!ok || Viol(AllyAtks(config, best, party), c.Order, margin) > 0) && SameAsForced()) early = true;
                    if (early)
                    {
                        stages.Add((movable.ToDictionary(b => b, SnapGear), steps.Count, sameFree, margin));
                        realized = true;
                        break;
                    }
                    if (!ok || Viol(AllyAtks(config, best, party), c.Order, margin) > 0) { ok = false; break; }
                    // 강제 없이 같은 로테를 돌려 강제 때와 같은 점수가 나오면 순위가 실제로 실현된 것.
                    double forced = ForcedScore(c.Order, c.Plan).RankScore;
                    double free = Math.Max(ScoreOnPlan(config, party, formation, c.Plan).RankScore,
                                           ScoreOnPlan(config, party, formation, best.BestRotationPlan).RankScore);
                    stages.Add((movable.ToDictionary(b => b, SnapGear), steps.Count, free, margin));
                    if (free >= forced * 0.985) { realized = true; break; }
                }
                if (stages.Count == 0)
                {
                    var af = AllyAtks(config, best, party);
                    best.GearLog.Add($"[공격력 순위] {OrderStr(c.Order)} — 장비 조정으로 실현 불가(자동장착 영웅의 부옵·메인옵으로 격차를 못 메움): "
                        + $"{steps.Count}수 후 남은 격차 {Viol(af, c.Order, 1):N0}, {AtkStr(af)}");
                    RestoreAll();
                    continue;
                }
                var stage = stages.OrderByDescending(x => x.Free).ThenBy(x => x.StepCount).First();
                foreach (var b in movable) PutGear(b, stage.Gear[b]);
                steps = steps.Take(stage.StepCount).ToList();
                var (fr, fp) = SearchRotationFor(config, party, formation, config.RotationBeamWidth, new[] { c.Plan, best.BestRotationPlan });
                if (fr != null)
                {
                    trials.Add((c.Order, movable.ToDictionary(b => b, SnapGear), steps, fr, fp, c.Refit));
                    if (!c.Refit) plainTrials++;
                    best.GearLog.Add($"[공격력 순위] {OrderStr(c.Order)}{(c.Refit ? "(수령 자급)" : "")} 시도: 강제 {c.R.TotalScore:N0} → 장비 조정 {steps.Count}수(여유 {stage.Margin:0}) 후 {fr.TotalScore:N0}"
                        + $"{(realized ? "" : " (강제 때와 수령자가 다름)")} — {AtkStr(AllyAtks(config, best, party))}");
                }
                RestoreAll();
            }

            // 추첨 평균 판정(JudgeSamples > 0) — 기댓값이 아니라 실제로 추첨한 판의 평균이 오르는 시도를 채택한다(기댓값은 내려갈 수 있다).
            if (jn > 0)
            {
                if (trials.Count == 0)
                {
                    best.GearLog.Add($"[공격력 순위] 유지 — 현재 {best.BestScore:N0}, 실현된 순위 후보 없음 ({clock.Elapsed.TotalMinutes:F1}분)");
                    return false;
                }
                if (double.IsNaN(judgeNow)) judgeNow = Judge(null, best.BestRotationPlan);
                int pickIdx = -1; double pickJ = double.NegativeInfinity;
                for (int ti = 0; ti < trials.Count; ti++)
                {
                    foreach (var b in movable) PutGear(b, trials[ti].Gear[b]);
                    double j = Judge(null, trials[ti].Plan);
                    best.GearLog.Add($"[공격력 순위] {OrderStr(trials[ti].Order)}{(trials[ti].Refit ? "(수령 자급)" : "")}: {jName} {j:N0} (현재 {judgeNow:N0}) · 기댓값 {trials[ti].R.TotalScore:N0} (현재 {best.BestScore:N0})");
                    if (j > pickJ) { pickJ = j; pickIdx = ti; }
                }
                RestoreAll();
                var pt = trials[pickIdx];
                bool adopt = pickJ > judgeNow * 1.003;
                double c0 = 0, c1 = 0;
                if (adopt)
                {
                    c0 = Judge(null, best.BestRotationPlan, true);
                    foreach (var b in movable) PutGear(b, pt.Gear[b]);
                    c1 = Judge(null, pt.Plan, true);
                    if (c1 <= c0 * 1.002) { adopt = false; RestoreAll(); }
                }
                if (!adopt)
                {
                    best.GearLog.Add($"[공격력 순위] 유지 — {jName} 현재 {judgeNow:N0}, 최고 시도 {OrderStr(pt.Order)} {pickJ:N0}"
                        + (c0 > 0 ? $" (확인 표본 {c0:N0} → {c1:N0}로 오르지 않음)" : "") + $" ({clock.Elapsed.TotalMinutes:F1}분)");
                    return false;
                }
                best.GearLog.Add($"[공격력 순위] 채택: {OrderStr(pt.Order)} 우선{(pt.Refit ? "(수령 자급)" : "")} — {jName} {judgeNow:N0} → {pickJ:N0} (확인 표본 {c0:N0} → {c1:N0}), "
                    + $"기댓값 {best.BestScore:N0} → {pt.R.TotalScore:N0}, {AtkStr(AllyAtks(config, best, party))} ({clock.Elapsed.TotalMinutes:F1}분)");
                foreach (var s in pt.Steps) best.GearLog.Add($"  [공격력 순위] {s}");
                best.BestScore = pt.R.TotalScore; best.BestRankScore = pt.R.RankScore; best.BestResult = pt.R; best.BestRotationPlan = pt.Plan;
                return true;
            }

            var win = trials.OrderByDescending(t => t.R.RankScore).ThenByDescending(t => t.R.TotalScore).FirstOrDefault();
            if (win.R == null || !IsBetterPick(win.R.TotalScore, win.R.RankScore, best.BestScore, best.BestRankScore))
            {
                best.GearLog.Add($"[공격력 순위] 유지 — 현재 {best.BestScore:N0}"
                    + (win.R != null ? $", 최고 시도 {OrderStr(win.Order)} {win.R.TotalScore:N0}" : ", 현재보다 높은 순위 후보 없음")
                    + $" ({clock.Elapsed.TotalMinutes:F1}분)");
                return false;
            }
            foreach (var b in movable) PutGear(b, win.Gear[b]);
            best.GearLog.Add($"[공격력 순위] 채택: {OrderStr(win.Order)} 우선 — 팀점수 {best.BestScore:N0} → {win.R.TotalScore:N0}, {AtkStr(AllyAtks(config, best, party))} ({clock.Elapsed.TotalMinutes:F1}분)");
            foreach (var s in win.Steps) best.GearLog.Add($"  [공격력 순위] {s}");
            best.BestScore = win.R.TotalScore; best.BestRankScore = win.R.RankScore; best.BestResult = win.R; best.BestRotationPlan = win.Plan;
            return true;
        }

        /// <summary>로테 빔 재탐색 + 후보 플랜 평가 → (최고 결과, 그 플랜). team 순서 = 진형 번호 순.</summary>
        private (SiegeBattleResult R, List<RotationDecision> Plan) SearchRotationFor(SiegeOptimizerConfig config,
            List<BattleCharacter> team, string formation, int beamWidth, IEnumerable<List<RotationDecision>> extraPlans)
        {
            var beam = new RotationBeamSearch(GearCompareSeed).Search(
                BuildSimConfig(config, team, formation), beamWidth, config.RotationMaxDepth, config.CounterattackSearchSeeds);
            var plans = new List<List<RotationDecision>>();
            if (beam.Plan != null && beam.Plan.Count > 0) plans.Add(beam.Plan);
            if (beam.RankPlan != null && beam.RankPlan.Count > 0) plans.Add(beam.RankPlan);
            if (extraPlans != null) plans.AddRange(extraPlans.Where(p => p != null && p.Count > 0));
            SiegeBattleResult pick = null; List<RotationDecision> pickPlan = null;
            foreach (var plan in plans)
            {
                var r = ScoreOnPlan(config, team, formation, plan);
                if (pick == null || IsBetterPick(r.TotalScore, r.RankScore, pick.TotalScore, pick.RankScore)) { pick = r; pickPlan = plan; }
            }
            if (config.PolishRotation && pick != null)
                (pick, pickPlan) = PolishPlan(config, team, formation, pick, pickPlan);
            Trial(config, team, formation, pickPlan, pick);
            return (pick, pickPlan);
        }

        /// <summary>
        /// 로테 다듬기 — 플랜의 각 스킬턴 칸에서 (가) 다른 영웅·스킬로 교체, (나) 3칸 이내의 칸과 맞바꾸기를 시도해
        /// 랭크 점수가 가장 많이 오르는 수를 적용하고, 한 바퀴 동안 개선이 없을 때까지 반복한다(최대 6바퀴, 무회귀).
        /// </summary>
        private static (SiegeBattleResult R, List<RotationDecision> Plan) PolishPlan(SiegeOptimizerConfig config,
            List<BattleCharacter> team, string formation, SiegeBattleResult start, List<RotationDecision> startPlan)
        {
            var plan = startPlan.Select(d => new RotationDecision { HeroIndex = d.HeroIndex, Skill = d.Skill, Hold = d.Hold }).ToList();
            var cur = start;
            var skills = new[] { SkillType.Skill1, SkillType.Skill2 };
            for (int pass = 0; pass < 6; pass++)
            {
                bool improved = false;
                for (int i = 0; i < plan.Count; i++)
                {
                    SiegeBattleResult bestR = null; Action bestApply = null;
                    void Consider(Action apply, Action undo)
                    {
                        apply();
                        var r = ScoreOnPlan(config, team, formation, plan);
                        undo();
                        if (IsBetterPick(r.TotalScore, r.RankScore, cur.TotalScore, cur.RankScore)
                            && (bestR == null || IsBetterPick(r.TotalScore, r.RankScore, bestR.TotalScore, bestR.RankScore)))
                        { bestR = r; bestApply = apply; }
                    }
                    var orig = plan[i];
                    for (int h = 0; h < team.Count; h++)
                        foreach (var sk in skills)
                        {
                            if (!orig.Hold && orig.HeroIndex == h && orig.Skill == sk) continue;
                            var cand = new RotationDecision { HeroIndex = h, Skill = sk };
                            int idx = i;
                            Consider(() => plan[idx] = cand, () => plan[idx] = orig);
                        }
                    for (int j = i + 1; j < plan.Count && j <= i + 3; j++)
                    {
                        int a = i, b = j;
                        Consider(() => (plan[a], plan[b]) = (plan[b], plan[a]), () => (plan[a], plan[b]) = (plan[b], plan[a]));
                    }
                    if (bestApply != null) { bestApply(); cur = bestR; improved = true; }
                }
                if (!improved) break;
            }
            return (cur, plan);
        }

        private static IEnumerable<List<T>> Permutations<T>(List<T> items)
        {
            if (items.Count <= 1) { yield return new List<T>(items); yield break; }
            for (int i = 0; i < items.Count; i++)
            {
                var rest = new List<T>(items); rest.RemoveAt(i);
                foreach (var p in Permutations(rest)) { p.Insert(0, items[i]); yield return p; }
            }
        }

        /// <summary>현재 장비 기준 아군 속공(진형 보너스·펫 포함).</summary>
        private static Dictionary<BattleCharacter, double> AllySpeeds(SiegeOptimizerConfig config, SiegeOptimizerResult best,
            List<BattleCharacter> party)
        {
            var bcfg = new BattleConfig
            {
                AllyParty = party, AllyPet = config.AllyPet, PetStar = config.PetStar, PetEnhance = config.PetEnhance,
                PetOptionAtkRate = config.PetOptionAtkRate, FormationName = best.BestFormation,
            };
            var bsim = new BattleSimulator();
            return party.ToDictionary(b => b, b => bsim.InitializeCharacterState(bcfg, b, party.IndexOf(b)).FinalSpd);
        }

        /// <summary>
        /// 진형 번호 순서 후보를 좁은 빔으로 훑는다 — 전열끼리·후열끼리 번호를 바꾼 모든 순서(전열이 앞 번호).
        /// 실제 행동 순서(속공 내림차순 → 번호)가 같은 것은 한 번만 본다. includeCurrent=false면 현재 순서는 제외.
        /// 반환 team 순서 = 진형 번호 순, Plan의 HeroIndex는 그 team 기준.
        /// </summary>
        private List<(List<BattleCharacter> Team, SiegeBattleResult R, List<RotationDecision> Plan)> ScreenOrders(
            SiegeOptimizerConfig config, SiegeOptimizerResult best, bool includeCurrent)
        {
            var party = best.BestParty;
            for (int i = 0; i < party.Count; i++)
                party[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;
            var front = party.Where(b => !b.IsBackPosition).ToList();
            var back = party.Where(b => b.IsBackPosition).ToList();
            var spd = AllySpeeds(config, best, party);
            string Key(List<BattleCharacter> team) => string.Join(">", team.Select((b, i) => (b, i))
                .OrderByDescending(x => spd[x.b]).ThenBy(x => x.i).Select(x => x.b.Character?.Name));

            var seen = new HashSet<string>();
            if (!includeCurrent) seen.Add(Key(party));
            int wScreen = config.PolishRotation ? Math.Max(4, config.RotationBeamWidth * 2 / 5) : Math.Max(6, config.RotationBeamWidth * 2 / 3);   // 폭 3은 좋은 순서를 놓친다(영상 장비: 폭3 10.77M / 폭6 12.04M)
            var cands = new List<(List<BattleCharacter> Team, SiegeBattleResult R, List<RotationDecision> Plan)>();
            var orders = new List<List<BattleCharacter>> { party };
            foreach (var fp in Permutations(front))
                foreach (var bp in Permutations(back))
                    orders.Add(fp.Concat(bp).ToList());
            foreach (var team in orders)
            {
                if (!seen.Add(Key(team))) continue;
                var (r, plan) = SearchRotationFor(config, team, best.BestFormation, wScreen,
                    new[] { RemapPlan(best.BestRotationPlan, party, team) });
                if (r != null) cands.Add((team, r, plan));
            }
            for (int i = 0; i < party.Count; i++) party[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;
            return cands;
        }

        private static List<RotationDecision> RemapPlan(List<RotationDecision> plan, List<BattleCharacter> from, List<BattleCharacter> to) =>
            plan?.Select(d => d.Hold ? new RotationDecision { Hold = true }
                                     : new RotationDecision { HeroIndex = to.IndexOf(from[d.HeroIndex]), Skill = d.Skill }).ToList();

        /// <summary>새 진형 번호 순서(team)와 그 결과를 best에 반영 — BestParty 순서·후열 마스크·반지 목록을 함께 옮긴다.</summary>
        private static void AdoptOrder(SiegeOptimizerResult best, List<BattleCharacter> team, SiegeBattleResult r, List<RotationDecision> plan)
        {
            var party = best.BestParty;
            var backSet = party.Where((b, i) => (best.BestMask & (1 << i)) != 0).ToHashSet();
            if (best.RingedAcc != null && best.RingedAcc.Count == party.Count)
                best.RingedAcc = team.Select(b => best.RingedAcc[party.IndexOf(b)]).ToList();
            int mask = 0;
            for (int i = 0; i < team.Count; i++) if (backSet.Contains(team[i])) mask |= 1 << i;
            best.BestParty = team; best.BestMask = mask;
            for (int i = 0; i < team.Count; i++) team[i].IsBackPosition = (mask & (1 << i)) != 0;
            best.BestScore = r.TotalScore; best.BestRankScore = r.RankScore;
            best.BestResult = r; best.BestRotationPlan = plan;
        }

        private static string OrderNames(List<BattleCharacter> t) => string.Join("·", t.Select(b => b.Character?.Name));

        /// <summary>
        /// 행동 순서(진형 번호) 후처리 — 순서 후보를 좁은 빔으로 훑고 상위 2개를 정식 빔으로 재탐색해
        /// 랭크 점수가 오르면 채택한다(무회귀). 채택 시 BestParty 순서 = 진형 번호 순.
        /// </summary>
        private bool ApplyActionOrder(SiegeOptimizerConfig config, SiegeOptimizerResult best)
        {
            var party = best.BestParty;
            var cands = ScreenOrders(config, best, includeCurrent: false);
            if (cands.Count == 0) return false;

            (List<BattleCharacter> Team, SiegeBattleResult R, List<RotationDecision> Plan) pick = default;
            foreach (var c in cands.OrderByDescending(c => c.R.RankScore).ThenByDescending(c => c.R.TotalScore).Take(2))
            {
                var (r, plan) = SearchRotationFor(config, c.Team, best.BestFormation, config.RotationBeamWidth,
                    new[] { c.Plan, RemapPlan(best.BestRotationPlan, party, c.Team) });
                if (r != null && (pick.R == null || IsBetterPick(r.TotalScore, r.RankScore, pick.R.TotalScore, pick.R.RankScore)))
                    pick = (c.Team, r, plan);
            }
            if (pick.R == null || !IsBetterPick(pick.R.TotalScore, pick.R.RankScore, best.BestScore, best.BestRankScore))
            {
                best.GearLog.Add($"[행동 순서] 유지: {OrderNames(party)} ({best.BestScore:N0}) — 다른 순서 {cands.Count}개 중 최고 {cands.Max(c => c.R.TotalScore):N0}");
                return false;
            }
            best.GearLog.Add($"[행동 순서] 채택: {OrderNames(party)} → {OrderNames(pick.Team)} (진형 번호 순), 팀점수 {best.BestScore:N0} → {pick.R.TotalScore:N0}");
            AdoptOrder(best, pick.Team, pick.R, pick.Plan);
            return true;
        }

        /// <summary>
        /// 속공 선행 후처리 — 자동장착 영웅 한 명씩 "아군 중 속공 1위"가 되도록 속공 부옵(1티어 = 4)을 넣어 보고,
        /// 그 상태에서 나머지 진형 번호 순서까지 함께 훑는다(선행 영웅 × 순서). 전체 후보 중 상위 2개를 정식 빔으로
        /// 재탐색해 랭크 점수가 오르면 채택한다(무회귀, 한 명만). 부옵은 장비 규칙을 지킨다: 부위당 4슬롯·합 9티어·슬롯 최대 6티어.
        /// 속공 1티어를 얻는 수 = (가) 속공 슬롯이 있으면 같은 부위의 다른 슬롯에서 1티어 이동, (나) 없으면 1티어짜리
        /// 슬롯 하나를 속공으로 교체. 수마다 현재 로테 점수 손실이 가장 작은 것을 고른다.
        /// </summary>
        private bool ApplySpeedLead(SiegeOptimizerConfig config, SiegeOptimizerResult best, HashSet<BattleCharacter> autoEquipped)
        {
            const string SPD = "속공";
            const double SpdPerTier = 4;
            const int MaxTier = 6, MaxNeed = 8;
            var party = best.BestParty;
            for (int i = 0; i < party.Count; i++)
                party[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;

            static List<List<(string Stat, int Tier)>> Snap(BattleCharacter bc) =>
                bc.Equipment.GetEquipments().Select(e => e.SubSlots.Select(x => (x.StatName, x.Tier)).ToList()).ToList();
            static void Put(BattleCharacter bc, List<List<(string Stat, int Tier)>> snap)
            {
                var eq = bc.Equipment.GetEquipments().ToList();
                for (int e = 0; e < eq.Count; e++)
                    for (int x = 0; x < eq[e].SubSlots.Count; x++)
                    { eq[e].SubSlots[x].StatName = snap[e][x].Stat; eq[e].SubSlots[x].Tier = snap[e][x].Tier; }
            }
            SiegeBattleResult SimPlan(List<RotationDecision> plan) => ScoreOnPlan(config, party, best.BestFormation, plan);

            var trials = new List<(BattleCharacter Hero, List<List<(string Stat, int Tier)>> Subs, double From, double To, int Need,
                List<BattleCharacter> Team, SiegeBattleResult R, List<RotationDecision> Plan)>();
            foreach (var bc in party.Where(autoEquipped.Contains).ToList())
            {
                if (bc.Equipment == null) continue;
                var spd0 = AllySpeeds(config, best, party);
                double mine = spd0[bc];
                double maxOther = party.Where(o => o != bc).Select(o => spd0[o]).DefaultIfEmpty(0).Max();
                if (mine > maxOther) continue;                                   // 이미 선행
                int need = (int)Math.Floor((maxOther - mine) / SpdPerTier) + 1;  // 초과에 필요한 속공 티어 수
                if (need > MaxNeed) continue;

                var orig = Snap(bc);
                var equips = bc.Equipment.GetEquipments().ToList();
                bool ok = true;
                for (int t = 0; t < need && ok; t++)
                {
                    Action bestDo = null; double bestRank = double.NegativeInfinity, bestTot = double.NegativeInfinity;
                    void Try(Action apply, Action undo)
                    {
                        apply();
                        var r = SimPlan(best.BestRotationPlan);
                        undo();
                        if (bestDo == null || IsBetterPick(r.TotalScore, r.RankScore, bestTot, bestRank))
                        { bestDo = apply; bestRank = r.RankScore; bestTot = r.TotalScore; }
                    }
                    foreach (var e in equips)
                    {
                        var spdSlot = e.SubSlots.FirstOrDefault(x => x.StatName == SPD);
                        if (spdSlot != null)
                        {
                            if (spdSlot.Tier >= MaxTier) continue;
                            foreach (var from in e.SubSlots.Where(x => x != spdSlot && !string.IsNullOrEmpty(x.StatName) && x.Tier > 1).ToList())
                                Try(() => { from.Tier--; spdSlot.Tier++; }, () => { from.Tier++; spdSlot.Tier--; });
                        }
                        else
                        {
                            foreach (var slot in e.SubSlots.Where(x => !string.IsNullOrEmpty(x.StatName) && x.Tier == 1).ToList())
                            {
                                string old = slot.StatName;
                                Try(() => slot.StatName = SPD, () => slot.StatName = old);
                            }
                        }
                    }
                    if (bestDo == null) ok = false; else bestDo();
                }
                double to = ok ? AllySpeeds(config, best, party)[bc] : mine;
                if (ok && to > maxOther)
                {
                    var subs = Snap(bc);
                    foreach (var c in ScreenOrders(config, best, includeCurrent: true))
                        trials.Add((bc, subs, mine, to, need, c.Team, c.R, c.Plan));
                }
                Put(bc, orig);
            }
            if (trials.Count == 0) return false;

            // 영웅별 최고 후보를 로그로 남기고, 전체 상위 2개만 정식 빔으로 재탐색.
            foreach (var g in trials.GroupBy(t => t.Hero))
            {
                var top = g.OrderByDescending(t => t.R.RankScore).ThenByDescending(t => t.R.TotalScore).First();
                best.GearLog.Add($"[{g.Key.Character.Name}] 속공 선행 후보: 속공 {top.From:0}→{top.To:0} (부옵 {top.Need}티어), 최고 순서 {OrderNames(top.Team)} = {top.R.TotalScore:N0} (현재 {best.BestScore:N0})");
            }
            (BattleCharacter Hero, List<List<(string Stat, int Tier)>> Subs, double From, double To, int Need,
                List<BattleCharacter> Team, SiegeBattleResult R, List<RotationDecision> Plan) pick = default;
            foreach (var t in trials.OrderByDescending(t => t.R.RankScore).ThenByDescending(t => t.R.TotalScore).Take(2))
            {
                var orig = Snap(t.Hero);
                Put(t.Hero, t.Subs);
                var (r, plan) = SearchRotationFor(config, t.Team, best.BestFormation, config.RotationBeamWidth, new[] { t.Plan });
                Put(t.Hero, orig);
                if (r != null && (pick.R == null || IsBetterPick(r.TotalScore, r.RankScore, pick.R.TotalScore, pick.R.RankScore)))
                    pick = (t.Hero, t.Subs, t.From, t.To, t.Need, t.Team, r, plan);
            }
            for (int i = 0; i < party.Count; i++) party[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;
            if (pick.R == null || !IsBetterPick(pick.R.TotalScore, pick.R.RankScore, best.BestScore, best.BestRankScore))
            {
                best.GearLog.Add($"[속공 선행] 미채택 — 최고 후보 {(pick.R != null ? pick.R.TotalScore.ToString("N0") : "-")} (현재 {best.BestScore:N0})");
                return false;
            }
            Put(pick.Hero, pick.Subs);
            best.GearLog.Add($"[{pick.Hero.Character.Name}] 속공 선행 채택: 속공 {pick.From:0}→{pick.To:0} (부옵 {pick.Need}티어), 진형 번호 순 {OrderNames(pick.Team)}, 팀점수 {best.BestScore:N0} → {pick.R.TotalScore:N0}");
            best.GearLog.Add(FormatGear(pick.Hero));
            AdoptOrder(best, pick.Team, pick.R, pick.Plan);
            return true;
        }

        private SiegeOptimizerResult OptimizeCore(SiegeOptimizerConfig config)
        {
            // 좌표상승 적용 대상 = 시작 시점 장비 미지정(자동장착) 영웅. 조합탐색 시엔 로테 HeroIndex 정합이 깨져 제외.
            bool canAscend = config.CoordinateAscentGear && config.AutoEquip
                             && (config.Candidates == null || config.Candidates.Count == 0);
            var autoTargets = canAscend
                ? config.FixedMembers.Concat(config.Candidates ?? new List<BattleCharacter>())
                    .Where(bc => bc != null && bc.Equipment == null).ToList()
                : new List<BattleCharacter>();

            var r1 = OptimizeOnce(config);
            if (!canAscend || r1?.BestParty == null || autoTargets.Count == 0) return r1;

            // 1패스 기어 스냅샷(공유객체 보존) + 최종 레짐을 기어평가에 피드백.
            //   전용무기 조율은 BattleCharacter가 아니라 공유 Character 객체에 얹히므로(SearchExclusiveWeapon이
            //   bc.Character.ExclusiveWeapon을 직접 교체) Equipment만 스냅샷하면 2패스 조율이 롤백 후에도 남는다.
            //   → r1 채택 시 점수·로테는 1패스 조율 기준인데 캐릭은 2패스 조율을 낀 상태가 돼 결과가 재현 불가였다.
            var p1Gear = autoTargets.Select(t => t.Equipment).ToList();
            var p1Exclusive = autoTargets.Select(t => t.Character?.ExclusiveWeapon).ToList();
            config.GearEvalFormation = r1.BestFormation;
            config.GearEvalBackRow = r1.BestBackRow != null ? new List<string>(r1.BestBackRow) : null;
            config.GearEvalRotation = (r1.BestRotationPlan != null && r1.BestRotationPlan.Count > 0)
                ? new List<RotationDecision>(r1.BestRotationPlan) : null;

            // 재장착 유도 후 2패스.
            foreach (var t in autoTargets) t.Equipment = null;
            var r2 = OptimizeOnce(config);

            // 무회귀: 2패스가 더 나으면 채택, 아니면 1패스 기어·자리를 공유객체에 복원해 반환.
            bool adopt2 = r2?.BestParty != null && IsBetterPick(r2.BestScore, r2.BestRankScore, r1.BestScore, r1.BestRankScore);
            // 진단 로그: 두 패스 점수와 미채택 패스의 세트 선택 내역을 채택 결과의 GearLog에 남긴다.
            {
                var kept = adopt2 ? r2 : r1; var dropped = adopt2 ? r1 : r2;
                kept.GearLog.Add($"[좌표상승] 1패스 {r1.BestScore:N0}(랭크 {r1.BestRankScore:N0}) / 2패스 "
                    + (r2?.BestParty != null ? $"{r2.BestScore:N0}(랭크 {r2.BestRankScore:N0})" : "실패") + $" → {(adopt2 ? 2 : 1)}패스 채택");
                if (dropped?.GearLog != null)
                    foreach (var l in dropped.GearLog.Where(l => l.Contains("세트 선택")))
                        kept.GearLog.Add($"  (미채택 {(adopt2 ? 1 : 2)}패스) {l}");
            }
            if (adopt2)
                return r2;
            for (int i = 0; i < autoTargets.Count; i++)
            {
                autoTargets[i].Equipment = p1Gear[i];
                if (autoTargets[i].Character != null) autoTargets[i].Character.ExclusiveWeapon = p1Exclusive[i];
            }
            for (int i = 0; i < r1.BestParty.Count; i++)
                r1.BestParty[i].IsBackPosition = (r1.BestMask & (1 << i)) != 0;
            if (r1.RingedAcc != null)
                for (int i = 0; i < r1.RingedAcc.Count && i < r1.BestParty.Count; i++)
                    if (r1.BestParty[i].Equipment != null) r1.BestParty[i].Equipment.Accessory = r1.RingedAcc[i];
            return r1;
        }

        private SiegeOptimizerResult OptimizeOnce(SiegeOptimizerConfig config)
        {
            int remaining = config.PartySize - config.FixedMembers.Count;
            if (remaining < 0) remaining = 0;

            // 장비 자동 장착 (R3 보스 기준, 영웅별 1회) — 팀 탐색 전에 끝내 재사용
            var gearLog = config.AutoEquip ? EquipCandidates(config) : new List<string>();

            SiegeOptimizerResult best = null;
            // (B) 메인딜러 후열 휴리스틱 후보: 자동로테 점수가 가장 높은 "최고딜 캐릭이 후열인" config.
            //   2-stage 근사 보정용 — cleanse→버스트 시너지는 자동로테 점수에 안 잡혀 우승 마스크에서
            //   누락되기 쉬우므로, 빔서치 후보에 항상 함께 포함한다(공성전 한정).
            SiegeOptimizerResult bestDealerBack = null;
            // (B2) 위 (B)는 "1위 딜러"만 본다 — 밸런스(후열2)에서 1위가 이미 후열이면 (B)가 best와 같아져
            //   2위 딜러-후열 config가 빔평가에서 누락된다(목요일 라이언). 보완: 후열이 데미지 상위
            //   requiredBack명과 정확히 일치하는("상위 N딜러 전원 후열") config를 진형별로 추적해 빔 후보에
            //   추가 → 2위 딜러 후열도 공정 비교. Key=진형, Value=그 진형의 최고 자동로테 config.
            var bestDealerBackFull = new Dictionary<string, SiegeOptimizerResult>();
            int evaluated = 0;
            var evalLog = new List<SiegeEvalEntry>();

            foreach (var combo in Combinations(config.Candidates, remaining))
            {
                var team = new List<BattleCharacter>(config.FixedMembers);
                team.AddRange(combo);
                if (team.Count == 0) continue;

                int n = team.Count;

                // [후열 = dummy DPS 상위] 팀별 허수아비 단타 순위 1회 계산 → 진형별 top-requiredBack을 후열로 강제.
                int[] dummyRank = null;
                if (config.DummyBackRow && config.ForcedBackRow == null)
                {
                    var dsim = new SiegeBattleSimulator(GearCompareSeed);
                    var dcfg = new SiegeBattleConfig
                    {
                        AllyParty = team, FormationName = "밸런스 진형", SiegeStage = config.SiegeStage,
                        AllyPet = config.AllyPet, PetStar = config.PetStar, PetEnhance = config.PetEnhance,
                        PetOptionAtkRate = config.PetOptionAtkRate, PetOptionDefRate = config.PetOptionDefRate,
                        PetOptionHpRate = config.PetOptionHpRate, MaxTurns = config.MaxTurns,
                    };
                    // 위치 중립(전원 전열)으로 재서 순위가 "지금 누가 후열인가"에 오염되지 않게 한다.
                    //   team은 공유·변형 객체라 2패스에선 1패스 후열 플래그가 남아 있고, 밸런스 진형에선 후열이
                    //   공%를 받아 dummy DPS가 부풀려진다 → 1패스 후열 멤버가 계속 상위로 나오는 자기강화 편향
                    //   (좌표상승의 "2패스 재탐색" 취지와 충돌). 순위 산정 후 원래 플래그를 복원한다.
                    var posBak = team.Select(t => t.IsBackPosition).ToArray();
                    foreach (var t in team) t.IsBackPosition = false;
                    var dps = new double[n];
                    for (int i = 0; i < n; i++)
                    {
                        double bd = -1;
                        foreach (var sk in team[i].Character?.Skills ?? Enumerable.Empty<Skill>())
                        {
                            if (sk.SkillType == SkillType.Normal || sk.SkillType == SkillType.Normal2 || (sk.IsAwakenOnly && !team[i].IsAwakened)) continue;
                            double d = dsim.EvaluateDummyNuke(dcfg, i, sk);
                            if (d > bd) bd = d;
                        }
                        dps[i] = bd;
                    }
                    for (int i = 0; i < n; i++) team[i].IsBackPosition = posBak[i];
                    dummyRank = Enumerable.Range(0, n).OrderByDescending(i => dps[i]).ToArray();
                }
                // 진형 강제 옵션 (실측 비교): null이면 탐색. 기본진형은 비스킷 2명 버프 한계로 제외(밸런스·보호만),
                //   IncludeBasicFormation=true면 기본까지 포함(비교·디버그용).
                var searchFormations = config.IncludeBasicFormation
                    ? Formations
                    : Formations.Where(f => f != "기본 진형").ToArray();
                var formationsToTry = string.IsNullOrEmpty(config.ForcedFormation)
                    ? searchFormations
                    : new[] { config.ForcedFormation };
                foreach (var formation in formationsToTry)
                {
                    // 진형별 후열 인원 고정(기본3·밸런스2·공격4·보호1). 후열공% × 인원 = 42 일정.
                    int requiredBack = GameDamageCalculator.Database.StatTable.FormationDb.Formations.TryGetValue(formation, out var fb)
                        ? System.Math.Min(fb.BackRowCount, n) : n;

                    // 후열 강제 옵션 (실측 비교): 캐릭 이름으로 후열 마스크 고정.
                    int? forcedMask = null;
                    if (config.ForcedBackRow != null)
                    {
                        int fm = 0;
                        for (int i = 0; i < n; i++)
                            if (config.ForcedBackRow.Contains(team[i].Character?.Name)) fm |= (1 << i);
                        forcedMask = fm;
                    }
                    else if (dummyRank != null)
                    {
                        // 후열 = 허수아비 단타 상위 requiredBack명 강제 (cadence 노이즈 무시, 도발 열무관).
                        int fm = 0;
                        for (int k = 0; k < requiredBack && k < dummyRank.Length; k++) fm |= (1 << dummyRank[k]);
                        forcedMask = fm;
                    }

                    // 자리(전/후열) 배치 탐색: 후열 인원이 정확히 requiredBack인 마스크만.
                    //   누구를 후열에 둘지가 핵심 변수 (보호진형 후열 1 → 메인딜러 1명).
                    //   이 (조합×진형)의 전 마스크 결과를 모아 메인딜러-후열(B2) 판정에 재사용한다.
                    var group = new List<(int Mask, SiegeBattleResult Result, List<string> BackRow)>();
                    for (int mask = 0; mask < (1 << n); mask++)
                    {
                        if (forcedMask.HasValue && mask != forcedMask.Value) continue;
                        if (System.Numerics.BitOperations.PopCount((uint)mask) != requiredBack) continue;
                        for (int i = 0; i < n; i++) team[i].IsBackPosition = (mask & (1 << i)) != 0;

                        // BuildSimConfig 경유 — AllyDeathPenalty를 반드시 함께 전달한다. 옛 인라인 config는
                        //   페널티를 빼먹어 이 단계의 RankScore가 TotalScore와 같아졌고(사망 무시), 자리·진형
                        //   선택에서 전멸 빌드 회피가 전혀 작동하지 않았다. 게다가 이 무페널티 RankScore가
                        //   뒤의 ScoreOnPlan(페널티 반영)과 섞여 비교돼 사망 빌드가 부당하게 이길 수 있었다.
                        var simConfig = BuildSimConfig(config, team, formation);
                        // 매 마스크 새 시뮬 인스턴스 — 공유 인스턴스는 시뮬 간 상태(쿨/카운터 등) 누적 오염 위험
                        //   (같은 config가 자리탐색 경로에 따라 다른 자동로테 점수를 내던 문제 방지).
                        var result = new SiegeBattleSimulator(GearCompareSeed).Simulate(simConfig);
                        evaluated++;
                        var backRow = team.Where(c => c.IsBackPosition).Select(c => c.Character.Name).ToList();
                        evalLog.Add(new SiegeEvalEntry
                        {
                            Formation = formation,
                            Party = team.Select(c => c.Character.Name).ToList(),
                            BackRow = backRow,
                            Score = result.TotalScore,
                            RoundScore = new Dictionary<int, double>(result.RoundScore),
                        });
                        group.Add((mask, result, backRow));

                        if (best == null || IsBetterPick(result.TotalScore, result.RankScore, best.BestScore, best.BestRankScore))
                        {
                            best = new SiegeOptimizerResult
                            {
                                BestParty = team,
                                BestFormation = formation,
                                BestScore = result.TotalScore,
                                BestRankScore = result.RankScore,
                                BestResult = result,
                                BestBackRow = backRow,
                                BestMask = mask,
                            };
                        }

                        // (B) 데미지 1위 캐릭이 후열인 config (자동로테 최고점, 전역). 기존 동작 유지.
                        var topDealer = result.CharacterResults.Count > 0
                            ? result.CharacterResults.OrderByDescending(c => c.TotalDamage).First() : null;
                        if (topDealer != null && backRow.Contains(topDealer.CharacterName)
                            && (bestDealerBack == null || IsBetterPick(result.TotalScore, result.RankScore, bestDealerBack.BestScore, bestDealerBack.BestRankScore)))
                            bestDealerBack = new SiegeOptimizerResult
                            {
                                BestParty = team, BestFormation = formation, BestScore = result.TotalScore,
                                BestRankScore = result.RankScore,
                                BestResult = result, BestBackRow = backRow, BestMask = mask,
                            };
                    }

                    // (B2) 이 (조합×진형)의 "상위 N딜러 전원 후열" config를 빔 후보로 추가(진형별 최고점).
                    //   딜러 식별을 config별 자동로테 데미지로 하면 자기모순 — 자동로테는 딜러-후열 시너지를
                    //   과소평가하므로 정작 후열딜러 config에서 그 딜러가 저평가돼 상위에서 빠진다(목요일 라이언).
                    //   대신 이 그룹 내 캐릭별 '최대' 데미지(전열 등 최선 배치에서 찍은 값)로 딜러를 가린 뒤,
                    //   그 상위 N명이 전원 후열인 config를 찾는다. requiredBack==1이면 (B)와 동일 → 제외(중복 빔 방지).
                    if (requiredBack >= 2 && group.Count > 0)
                    {
                        var heroMax = new Dictionary<string, double>();
                        foreach (var g in group)
                            foreach (var cr in g.Result.CharacterResults)
                                heroMax[cr.CharacterName] = System.Math.Max(
                                    heroMax.TryGetValue(cr.CharacterName, out var v) ? v : 0, cr.TotalDamage);
                        // 딜러 식별 = 역할(공격형/마법형) 우선, 그 안에서 데미지. 데미지(heroMax)만 쓰면
                        //   전열 배치에서 후열한정 버프(지크 물공증) 못 받아 딜 낮은 딜러(금요일 라이언)가
                        //   상위에서 빠져 후열 후보에서 누락됨 → 라이언 후열(17.5M)을 못 찾던 버그.
                        bool IsDealerRole(string nm)
                        {
                            var ty = team.FirstOrDefault(x => x.Character?.Name == nm)?.Character?.Type;
                            return ty == "공격형" || ty == "마법형";
                        }
                        // 역할이 딜러여도 그 요일 딜이 미미하면(그룹 1위의 5% 미만) 유틸로 취급해 후열 강제 후보에서 제외.
                        //   (수요일 라이언: 공격형이지만 마법덱에선 쿨감·면역 유틸이라 딜 0.3% → 후열 자리 낭비.)
                        double maxDmgG = heroMax.Values.DefaultIfEmpty(0).Max();
                        bool IsActiveDealer(string nm) => IsDealerRole(nm) && heroMax.GetValueOrDefault(nm) >= maxDmgG * 0.05;
                        var carries = heroMax.OrderByDescending(kv => IsActiveDealer(kv.Key) ? 1 : 0)
                            .ThenByDescending(kv => kv.Value).Take(requiredBack)
                            .Select(kv => kv.Key).ToHashSet();
                        foreach (var (m, r, br) in group)
                            if (br.Count == carries.Count && br.All(carries.Contains)
                                && (!bestDealerBackFull.TryGetValue(formation, out var cf) || IsBetterPick(r.TotalScore, r.RankScore, cf.BestScore, cf.BestRankScore)))
                                bestDealerBackFull[formation] = new SiegeOptimizerResult
                                {
                                    BestParty = team, BestFormation = formation, BestScore = r.TotalScore,
                                    BestRankScore = r.RankScore,
                                    BestResult = r, BestBackRow = br, BestMask = m,
                                };
                    }
                }
            }

            if (best != null)
            {
                // 빔 후보들의 우승 로테 모음 — 생존반지 후처리(ApplySurvivalRings) 後 재평가에 재사용.
                var crossPlans = new List<List<RotationDecision>>();
                // 최종 best config(진형·자리·기어)에 스킬 로테이션 빔서치 → 로테이션 최적 점수·플랜.
                // 진형·자리·기어 탐색은 자동 로테이션 점수로 했으므로 2단계 근사. 단, 자동로테는
                // cleanse→버스트 시너지(메인딜러 후열 가치)를 과소평가 → 메인딜러-후열 후보(B)를
                // 빔서치 후보에 함께 넣고, 빔 점수가 더 높은 쪽을 채택해 근사 오류를 보정한다.
                if (config.OptimizeRotation)
                {
                    // 후보군: 자동로테 우승 + 메인딜러-후열(B) + 상위N딜러-전원후열(B2, 진형별).
                    //   (팀·진형·마스크)가 같은 config는 중복 빔서치 방지로 제외.
                    var beamCands = new List<SiegeOptimizerResult> { best };
                    void AddCand(SiegeOptimizerResult c)
                    {
                        if (c == null) return;
                        bool dup = beamCands.Any(b => ReferenceEquals(b.BestParty, c.BestParty)
                            && b.BestFormation == c.BestFormation && b.BestMask == c.BestMask);
                        if (!dup) beamCands.Add(c);
                    }
                    AddCand(bestDealerBack);
                    foreach (var full in bestDealerBackFull.Values) AddCand(full);

                    // 기준선 재평가: 마스크 탐색은 단일 시드(GearCompareSeed)로 점수를 냈는데, 아래 빔·교차수분
                    //   후보는 ScoreOnPlan(N시드 평균)으로 잰다. 그대로 비교하면 "단일시드 고점 vs 기대값"의
                    //   비대칭이라, 시드 777이 자동로테에 유리한 요일(일요일)에선 기대값이 더 높은 플랜이 기각되고
                    //   보고 점수도 단일시드 고점으로 남는다(평균 정책의 취지 위배). N>1이면 자동로테(plan=null)를
                    //   같은 평균 기준으로 다시 재서 기준선을 맞춘다.
                    int evalN = System.Math.Max(1, System.Math.Max(config.CounterattackSearchSeeds, config.EvalSeeds));
                    if (evalN > 1)
                        foreach (var cand in beamCands)
                        {
                            for (int i = 0; i < cand.BestParty.Count; i++)
                                cand.BestParty[i].IsBackPosition = (cand.BestMask & (1 << i)) != 0;
                            var autoAvg = ScoreOnPlan(config, cand.BestParty, cand.BestFormation, null);
                            cand.BestScore = autoAvg.TotalScore;
                            cand.BestRankScore = autoAvg.RankScore;
                            cand.BestResult = autoAvg;
                        }

                    foreach (var cand in beamCands)
                    {
                        // team 객체가 탐색·다른 후보 빔으로 변형되므로 이 후보 자리 배치를 재적용 후 빔.
                        for (int i = 0; i < cand.BestParty.Count; i++)
                            cand.BestParty[i].IsBackPosition = (cand.BestMask & (1 << i)) != 0;
                        cand.AutoRotationScore = cand.BestScore;
                        var beam = new RotationBeamSearch(GearCompareSeed).Search(
                            BuildSimConfig(config, cand.BestParty, cand.BestFormation),
                            config.RotationBeamWidth, config.RotationMaxDepth, config.CounterattackSearchSeeds);
                        // 빔은 반격 OFF(0%)로 로테를 골랐다 → 채택·비교 점수는 반격 ON(실전·단일시드)으로 재평가.
                        //   금요일(제이브)만 OFF≠ON; 그 외 보스는 반격 없어 동일(회귀 없음). 비교는 RankScore(생존 페널티).
                        //   raw 트랙(Plan)·생존 트랙(RankPlan) 둘 다 평가해 IsBetterPick(생존 우선)으로 채택.
                        var beamPlans = new List<List<RotationDecision>> { beam.Plan };
                        if (beam.RankPlan != null && !ReferenceEquals(beam.RankPlan, beam.Plan))
                            beamPlans.Add(beam.RankPlan);
                        foreach (var bp in beamPlans)
                        {
                            var beamOn = ScoreOnPlan(config, cand.BestParty, cand.BestFormation, bp);
                            if (IsBetterPick(beamOn.TotalScore, beamOn.RankScore, cand.BestScore, cand.BestRankScore))
                            {
                                cand.BestScore = beamOn.TotalScore;
                                cand.BestRankScore = beamOn.RankScore;
                                cand.BestResult = beamOn;
                                cand.BestRotationPlan = bp;
                            }
                        }
                    }

                    // 교차수분: 각 후보의 빔 플랜을 다른 후보 config에도 평가해, 빔이 그 config에서 못 찾은
                    //   더 높은 로테(다른 자리/진형의 우승 로테)를 채택한다. 로테는 (HeroIndex,Skill) 리스트라
                    //   자리·진형 무관 → 교차적용 가능. (목요일: 전열 우승로테를 라이언-후열 자리에 적용하면
                    //   후열 자체 빔보다 높음 — 빔이 후열을 지역최적으로 저평가한 것을 교정.) 무회귀(더 높을 때만).
                    crossPlans = beamCands
                        .Where(c => c.BestRotationPlan != null && c.BestRotationPlan.Count > 0)
                        .Select(c => c.BestRotationPlan).ToList();
                    // 외부 시드 로테 주입(프로필 간 교차수분 등) — 빔이 못 찾은 더 높은 로테를 교차평가로 회수.
                    if (config.SeedRotations != null)
                        crossPlans.AddRange(config.SeedRotations.Where(p => p != null && p.Count > 0));
                    foreach (var cand in beamCands)
                    {
                        for (int i = 0; i < cand.BestParty.Count; i++)
                            cand.BestParty[i].IsBackPosition = (cand.BestMask & (1 << i)) != 0;
                        foreach (var plan in crossPlans)
                        {
                            if (ReferenceEquals(plan, cand.BestRotationPlan)) continue;   // 자기 플랜은 이미 반영됨
                            var r = ScoreOnPlan(config, cand.BestParty, cand.BestFormation, plan);
                            if (IsBetterPick(r.TotalScore, r.RankScore, cand.BestScore, cand.BestRankScore))
                            {
                                cand.BestScore = r.TotalScore;
                                cand.BestRankScore = r.RankScore;
                                cand.BestResult = r;
                                cand.BestRotationPlan = plan;
                            }
                        }
                        Trial(config, cand.BestParty, cand.BestFormation, cand.BestRotationPlan, cand.BestResult);   // 진형·자리 후보별 최고 로테
                    }
                    // 각 빔 후보에 생존반지+로테재최적화를 적용한 뒤 best 선정 — 딜러 후열 빌드가
                    //   "생존반지 전 점수"로 탈락하던 버그 수정. (라이언/타카 후열은 생존반지로 살리면 딜이
                    //   두 배인데, 1차빔은 사망 페널티로 RankScore가 낮아 기본진형에 밀려 후처리를 못 받았음.)
                    //   team 공유 객체라 cand마다 장신구를 백업→적용→평가→원복하고, best의 반지 구성은 RingedAcc에 저장.
                    if (config.AutoEquip && config.EnableSurvivalRings)
                    {
                        foreach (var cand in beamCands)
                        {
                            for (int i = 0; i < cand.BestParty.Count; i++)
                                cand.BestParty[i].IsBackPosition = (cand.BestMask & (1 << i)) != 0;
                            var accBak = cand.BestParty.Select(p => p.Equipment?.Accessory).ToList();
                            if (ApplySurvivalRings(config, cand) && config.OptimizeRotation)
                                ReoptimizeRotationAfterRings(config, cand, crossPlans);
                            cand.RingedAcc = cand.BestParty.Select(p => p.Equipment?.Accessory).ToList();
                            for (int i = 0; i < accBak.Count; i++)
                                if (cand.BestParty[i].Equipment != null) cand.BestParty[i].Equipment.Accessory = accBak[i];
                        }
                    }
                    // 생존(RankScore) 최고 후보 채택, 동률이면 raw(보고 점수) 높은 쪽 — IsBetterPick과 동일 기준.
                    best = beamCands.OrderByDescending(c => c.BestRankScore).ThenByDescending(c => c.BestScore).First();
                }

                best.EvaluatedCount = evaluated;
                best.GearLog = gearLog;
                best.EvalLog = evalLog;
                // team은 공유·변형 객체이므로 최종 채택 config의 자리 배치 + 생존반지 구성을 마지막에 확정 재적용.
                for (int i = 0; i < best.BestParty.Count; i++)
                    best.BestParty[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;
                if (best.RingedAcc != null)
                    for (int i = 0; i < best.RingedAcc.Count && i < best.BestParty.Count; i++)
                        if (best.BestParty[i].Equipment != null) best.BestParty[i].Equipment.Accessory = best.RingedAcc[i];

                // OptimizeRotation=false(빔 미사용)면 빔 후보 경로를 안 타므로 여기서 생존반지 후처리(기존 동작).
                if (config.AutoEquip && config.EnableSurvivalRings && !config.OptimizeRotation)
                    ApplySurvivalRings(config, best);
            }
            return best ?? new SiegeOptimizerResult { EvaluatedCount = 0, GearLog = gearLog, EvalLog = evalLog };
        }

        // 장비 후보(세트) 비교용 풀시뮬 고정 시드 — 후보 간 동일 RNG로 공정 비교.
        private const int GearCompareSeed = 777;

        /// <summary>선택 비교: 생존(RankScore=raw−사망페널티) 우선, 사실상 동률(±eps)일 때만 raw로 tie-break.
        ///   사망 빌드가 최종 채택되려면 사망당 20만 이상의 raw 우위가 필요 → 산발 사망 고점은 허용하되
        ///   "후반 줄사망" 빌드(예: 토요일 4사망 12.10M가 생존 빌드를 밀어내던 문제)는 걸러진다.
        ///   고점 라인 탐색 자체는 빔이 raw 트랙(Plan)과 생존 트랙(RankPlan)을 모두 유지하므로 가려지지 않는다.</summary>
        private static bool IsBetterPick(double total, double rank, double bestTotal, double bestRank)
        {
            const double eps = 1.0;   // 동률 간주 한계(딜)
            if (rank > bestRank + eps) return true;
            if (rank < bestRank - eps) return false;
            return total > bestTotal;   // rank 동률 → raw(보고 점수) 높은 쪽
        }

        /// <summary>저장된 빌드(SiegeBuildStore) 재평가용 — 탐색과 같은 조건(시드 수·사망 페널티·타게팅)으로 한 빌드를 점수 낸다.
        ///   party는 진형 번호 순, IsBackPosition이 맞춰져 있어야 한다.</summary>
        public static SiegeBattleResult EvaluateBuild(SiegeOptimizerConfig config, List<BattleCharacter> party,
            string formation, List<RotationDecision> plan) => ScoreOnPlan(config, party, formation, plan);

        /// <summary>한 빌드의 판별 점수 분포 — 치명·약점을 실제로 추첨한 판(CritSampleSeed 1..samples)을 돌려 요약한다.
        ///   BestOfN = "하루 tries판 중 최고점"의 기대치 = Σ x(i)·[(i/K)^N − ((i−1)/K)^N] (오름차순 표본).
        ///   점수는 랭크 점수(사망 페널티 포함) 기준 — 사망이 없으면 실제 점수와 같다.</summary>
        public sealed class ScoreDist
        {
            public int Samples, Tries;
            public double Mean, P10, P50, P90, Max, BestOfN;
        }

        public static ScoreDist ScoreDistribution(SiegeOptimizerConfig config, List<BattleCharacter> party, string formation,
            List<RotationDecision> plan, int samples, int tries, int seedOffset = 0)
        {
            var xs = new List<double>(samples);
            int? keep = config.CritSampleSeed;
            try
            {
                for (int i = 1; i <= samples; i++)
                {
                    config.CritSampleSeed = seedOffset + i;
                    xs.Add(ScoreOnPlan(config, party, formation, plan).RankScore);
                }
            }
            finally { config.CritSampleSeed = keep; }
            xs.Sort();
            double emax = 0;
            for (int i = 1; i <= samples; i++)
                emax += xs[i - 1] * (System.Math.Pow((double)i / samples, tries) - System.Math.Pow((double)(i - 1) / samples, tries));
            double Q(double q) => xs[System.Math.Min(samples - 1, (int)(q * samples))];
            return new ScoreDist { Samples = samples, Tries = tries, Mean = xs.Average(), P10 = Q(0.1), P50 = Q(0.5), P90 = Q(0.9), Max = xs[samples - 1], BestOfN = emax };
        }

        /// <summary>추첨 판 평균 — 치명·약점·단일 타격 대상을 실제로 추첨한 판(추첨 시드 seedOffset+1..samples)을 한 판씩 돌린 랭크 점수의 평균.
        ///   판마다 적의 대상 선택·반격 난수(시뮬 시드)도 함께 바꾼다. 비교할 빌드끼리 같은 시드를 쓰므로 차이의 잡음이 작다.
        ///   config.HighestAtkAllyOrder가 걸려 있으면 그 수령 순위 강제 그대로 잰다. party는 진형 번호 순, IsBackPosition이 맞춰져 있어야 한다.</summary>
        public static double SampleMean(SiegeOptimizerConfig config, List<BattleCharacter> party, string formation,
            List<RotationDecision> plan, int samples, int seedOffset = 0)
        {
            var sc = BuildSimConfig(config, party, formation);
            sc.RotationPlan = plan;
            double sum = 0;
            for (int i = 1; i <= samples; i++)
            {
                sc.CritSampleSeed = seedOffset + i;
                sum += new SiegeBattleSimulator(GearCompareSeed + i - 1).Simulate(sc).RankScore;
            }
            return sum / System.Math.Max(1, samples);
        }

        /// <summary>[진단] 저장된 빌드의 1타 데미지 분해 — 인게임에서 본 숫자와 대조용(SiegeBattleSimulator.EvaluateHitBreakdown).
        ///   round 라운드의 targetName 적에게 dealerIndex 영웅이 skill을 썼을 때의 치명/약점 4조합 피해와 입력 계수.</summary>
        public static HitBreakdown EvaluateHit(SiegeOptimizerConfig config, List<BattleCharacter> party, string formation,
            int dealerIndex, Skill skill, int round, string targetName, double targetHpPct, IEnumerable<(int AllyIndex, SkillType Skill)> active)
        {
            var sc = BuildSimConfig(config, party, formation);
            return new SiegeBattleSimulator(GearCompareSeed).EvaluateHitBreakdown(sc, dealerIndex, skill, round, targetName, targetHpPct, active);
        }

        /// <summary>[진단] 시뮬 시드(적의 대상 선택·반격·확률 효과 난수)를 seedIndex만큼 옮겨 한 판 돌린다. 탐색은 평가 시드 수(EvalSeeds)만큼만
        ///   보므로, 저장된 빌드가 탐색에 쓴 시드에만 맞춰진 것인지 볼 때 쓴다. critSeed가 있으면 치명·약점도 그 시드로 추첨한다.</summary>
        public static SiegeBattleResult EvaluateBuildSeed(SiegeOptimizerConfig config, List<BattleCharacter> party, string formation,
            List<RotationDecision> plan, int seedIndex, int? critSeed = null)
        {
            var sc = BuildSimConfig(config, party, formation);
            sc.RotationPlan = plan;
            if (critSeed.HasValue) sc.CritSampleSeed = critSeed;
            return new SiegeBattleSimulator(GearCompareSeed + seedIndex).Simulate(sc);
        }

        /// <summary>부옵 다듬기 — SiegeOptimizerConfig.SearchSubPolish 설명 참조. best의 장비(부옵 티어)를 직접 고친다. 반환 = 채택 여부.</summary>
        private bool ApplySubPolish(SiegeOptimizerConfig config, SiegeOptimizerResult best, HashSet<BattleCharacter> autoEquipped,
            int maxRounds = 12, double minShare = 0.05)
        {
            var party = best.BestParty; string formation = best.BestFormation; var plan = best.BestRotationPlan;
            if (party == null || plan == null || plan.Count == 0) return false;
            for (int i = 0; i < party.Count; i++) party[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;
            var cur = ScoreOnPlan(config, party, formation, plan);
            double total = Math.Max(1, cur.TotalScore);
            var heroes = party.Where(b => autoEquipped.Contains(b) && b.Equipment != null
                && (cur.CharacterResults.FirstOrDefault(c => c.CharacterName == b.Character.Name)?.TotalDamage ?? 0) / total >= minShare).ToList();
            if (heroes.Count == 0) return false;
            string[] stats = { "치명타확률%", "치명타피해%", "공격력%" };
            var pairs = stats.SelectMany(f => stats.Where(t => t != f).Select(t => (From: f, To: t))).ToList();
            string[] partName = { "무기1", "무기2", "방어구1", "방어구2" };
            int jn = Math.Max(0, config.JudgeSamples);
            int cn = jn > 0 ? jn * 3 : 192;
            double Confirm() => SampleMean(config, party, formation, plan, cn, 500_000);
            double confCur = double.NaN;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            double start = cur.TotalScore;
            bool changed = false;
            for (int round = 1; round <= maxRounds; round++)
            {
                var cands = new List<(double Rank, double Total, Models.SubStatSlot A, Models.SubStatSlot B, string Desc)>();
                int tried = 0;
                foreach (var h in heroes)
                {
                    var eqs = h.Equipment.GetEquipments().ToList();
                    for (int ei = 0; ei < eqs.Count; ei++)
                        foreach (var (f, t) in pairs)
                        {
                            var a = eqs[ei].SubSlots.FirstOrDefault(x => x.StatName == f && x.Tier > 1);
                            var b = eqs[ei].SubSlots.FirstOrDefault(x => x.StatName == t && x.Tier < 6);
                            if (a == null || b == null) continue;
                            a.Tier--; b.Tier++;
                            var r = ScoreOnPlan(config, party, formation, plan);
                            a.Tier++; b.Tier--;
                            tried++;
                            if (r.RankScore > cur.RankScore * 1.0003)
                                cands.Add((r.RankScore, r.TotalScore, a, b, $"{h.Character.Name} {(ei < partName.Length ? partName[ei] : $"부위{ei + 1}")} {f} → {t}"));
                        }
                }
                if (cands.Count == 0)
                {
                    best.GearLog.Add($"[부옵 다듬기] {round}회차: 후보 {tried}개 — 더 오르는 이동 없음 ({clock.Elapsed.TotalMinutes:F1}분)");
                    break;
                }
                if (double.IsNaN(confCur)) confCur = Confirm();
                bool took = false;
                foreach (var c in cands.OrderByDescending(x => x.Rank).ThenByDescending(x => x.Total).Take(3))
                {
                    c.A.Tier--; c.B.Tier++;
                    double cf = Confirm();
                    bool ok = jn > 0 ? cf > confCur * 1.0003 : cf >= confCur * 0.9997;
                    if (!ok)
                    {
                        c.A.Tier++; c.B.Tier--;
                        best.GearLog.Add($"[부옵 다듬기] {round}회차: {c.Desc} — 탐색 점수 {cur.TotalScore:N0} → {c.Total:N0}이지만 확인 추첨 평균({cn}판) {confCur:N0} → {cf:N0}라 버림");
                        continue;
                    }
                    var r = ScoreOnPlan(config, party, formation, plan);
                    best.GearLog.Add($"[부옵 다듬기] {round}회차 채택: {c.Desc} 1티어 — {cur.TotalScore:N0} → {r.TotalScore:N0} (확인 추첨 평균 {cn}판 {confCur:N0} → {cf:N0}) · 후보 {tried}개 ({clock.Elapsed.TotalMinutes:F1}분)");
                    cur = r; confCur = cf; took = true; changed = true;
                    break;
                }
                if (!took) break;
            }
            if (changed)
            {
                best.GearLog.Add($"[부옵 다듬기] {start:N0} → {cur.TotalScore:N0}");
                best.BestResult = cur; best.BestScore = cur.TotalScore; best.BestRankScore = cur.RankScore;
            }
            return changed;
        }

        /// <summary>[도구용] 이미 완성된 빌드(파티 장비·자리·플랜)에 부옵 다듬기 단계만 돌린다. party의 장비를 직접 고친다.
        ///   반환 = (결과, 로그, 채택 여부).</summary>
        public (SiegeBattleResult R, List<string> Log, bool Changed) RunSubPolish(SiegeOptimizerConfig config,
            List<BattleCharacter> party, string formation, List<RotationDecision> plan)
        {
            int mask = 0;
            for (int i = 0; i < party.Count; i++) if (party[i].IsBackPosition) mask |= 1 << i;
            var start = ScoreOnPlan(config, party, formation, plan);
            var best = new SiegeOptimizerResult
            {
                BestParty = party, BestFormation = formation, BestMask = mask, BestRotationPlan = plan,
                BestScore = start.TotalScore, BestRankScore = start.RankScore, BestResult = start,
            };
            _trialPhase = "부옵 다듬기";
            bool changed = ApplySubPolish(config, best, party.ToHashSet());
            return (best.BestResult, best.GearLog, changed);
        }

        /// <summary>[도구용] 이미 완성된 빌드(파티 장비·자리·플랜)에 공격력 순위 단계(수령 자급 포함)만 돌린다 — 다시 탐색하지 않고
        ///   저장된 빌드를 손볼 때. party의 장비를 직접 고친다. 반환 = (결과, 플랜, 로그, 채택 여부).</summary>
        public (SiegeBattleResult R, List<RotationDecision> Plan, List<string> Log, bool Changed) RunAtkRank(SiegeOptimizerConfig config,
            List<BattleCharacter> party, string formation, List<RotationDecision> plan)
        {
            int mask = 0;
            for (int i = 0; i < party.Count; i++) if (party[i].IsBackPosition) mask |= 1 << i;
            var start = ScoreOnPlan(config, party, formation, plan);
            var best = new SiegeOptimizerResult
            {
                BestParty = party, BestFormation = formation, BestMask = mask, BestRotationPlan = plan,
                BestScore = start.TotalScore, BestRankScore = start.RankScore, BestResult = start,
                BestBackRow = party.Where(p => p.IsBackPosition).Select(p => p.Character.Name).ToList(),
            };
            _trialPhase = "공격력 순위";
            bool changed = ApplyAtkRank(config, best, party.ToHashSet());
            for (int i = 0; i < party.Count; i++) party[i].IsBackPosition = (mask & (1 << i)) != 0;
            return (best.BestResult, best.BestRotationPlan, best.GearLog, changed);
        }

        /// <summary>
        /// N판 기대 손질 — 유저는 평균이 아니라 "하루 N판 중 가장 잘 나온 판"을 노린다(2026-11-24 유저: 하루 5번, 치확·약확을 조금 내리고
        ///   치피·공격력을 챙기되 너무 내리면 의미 없음, 약점은 터져야 함). 평균 최대 빌드에서 출발해 딜 비중이 minShare 이상인 영웅의
        ///   부옵 티어를 같은 부위 안에서 한 칸씩 옮겨 보고(치확·약확 ↔ 치피·공격력%, 양방향), "N판 중 최고점 기대"가 가장 많이 오르는
        ///   이동을 채택한다. 오르지 않으면 멈춘다. 모든 후보를 같은 추첨 시드로 재므로 비교 잡음이 작다.
        ///   약확이나 라운드 클리어를 맡은 딜러의 치확처럼 "안 터지면 크게 깎이는" 옵션은 분포 하단이 무너져 저절로 남는다.
        ///   party의 장비(부옵 티어)를 직접 고친다. 반환 = (손질 전 분포, 손질 후 분포).
        /// </summary>
        public (ScoreDist Before, ScoreDist After) TuneBestOfN(SiegeOptimizerConfig config, List<BattleCharacter> party, string formation,
            List<RotationDecision> plan, List<string> log, int tries = 5, int samples = 300, int maxRounds = 16, double minShare = 0.05,
            ICollection<string> onlyHeroes = null, bool lockWeak = true, bool supportKillPass = true)
        {
            // lockWeak(기본): 약확은 옮기지 않는다 — 유저 지침 "약점공격은 무조건 터져야". 풀면 5판 기대는 조금 오르지만(토요일 +8만)
            //   주력기 약점이 96%로 내려가고, 버프 타이밍이 어긋나면 손실이 커진다.
            string[] chance = lockWeak ? new[] { "치명타확률%" } : new[] { "치명타확률%", "약점공격확률%" };
            string[] power = { "치명타피해%", "공격력%" };
            var pairs = chance.SelectMany(c => power.SelectMany(w => new[] { (From: c, To: w), (From: w, To: c) })).ToList();
            var ev0 = ScoreOnPlan(config, party, formation, plan);
            double total = System.Math.Max(1, ev0.TotalScore);
            var dealers = party.Where(b => b.Equipment != null
                && (ev0.CharacterResults.FirstOrDefault(c => c.CharacterName == b.Character.Name)?.TotalDamage ?? 0) / total >= minShare
                && (onlyHeroes == null || onlyHeroes.Contains(b.Character.Name))).ToList();
            var before = ScoreDistribution(config, party, formation, plan, samples, tries);
            var cur = before;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            log?.Add($"[{tries}판 기대] 시작: 평균 {before.Mean:N0} · {tries}판 중 최고 기대 {before.BestOfN:N0} (표본 {samples}판, 대상 {string.Join("·", dealers.Select(d => d.Character.Name))})");
            string[] partName = { "무기1", "무기2", "방어구1", "방어구2" };
            // 처치 확정 손질(supportKillPass) — 딜 비중이 minShare 미만인 영웅(지원)이 몹 라운드 처치·디버프 같은 "터져야 하는 한 방"을
            //   맡은 경우. 기댓값 시뮬은 "평균 피해 ≥ 몹 생명력"을 확정 처치로 보므로 탐색이 그 영웅의 치확·약확을 챙기지 않는다
            //   (2026-12-07 일요일: 비스킷 리프 어택 치확 77%·약확 50% → 2라운드 0턴 전환이 72%만 재현, 실패 판은 -500만).
            //   지원 영웅은 치피·공격력%를 덜어도 고점이 거의 안 내려가므로, 치피·공격력% → 치확·약확 이동 중 "표본 평균"이 가장 많이
            //   오르는 것을 채택한다(N판 기대가 내려가지 않는 범위). 딜러 손질보다 먼저 돌려 딜러가 안정된 전개 위에서 손질되게 한다.
            if (supportKillPass)
            {
                var supports = party.Where(b => b.Equipment != null && !dealers.Contains(b)
                    && (onlyHeroes == null || onlyHeroes.Contains(b.Character.Name))).ToList();
                var upPairs = new[] { "치명타피해%", "공격력%" }.SelectMany(w => new[] { (From: w, To: "치명타확률%"), (From: w, To: "약점공격확률%") }).ToList();
                for (int round = 1; round <= maxRounds && supports.Count > 0; round++)
                {
                    ScoreDist bestD = null; Models.SubStatSlot bestA = null, bestB = null; string bestDesc = null;
                    int tried = 0;
                    foreach (var h in supports)
                    {
                        var eqs = h.Equipment.GetEquipments().ToList();
                        for (int ei = 0; ei < eqs.Count; ei++)
                            foreach (var (f, t) in upPairs)
                            {
                                var a = eqs[ei].SubSlots.FirstOrDefault(x => x.StatName == f && x.Tier > 1);
                                var b = eqs[ei].SubSlots.FirstOrDefault(x => x.StatName == t && x.Tier < 6);
                                if (a == null || b == null) continue;
                                a.Tier--; b.Tier++;
                                var d = ScoreDistribution(config, party, formation, plan, samples, tries);
                                a.Tier++; b.Tier--;
                                tried++;
                                if (d.BestOfN < cur.BestOfN * 0.9997) continue;
                                if (bestD == null || d.Mean > bestD.Mean)
                                { bestD = d; bestA = a; bestB = b; bestDesc = $"{h.Character.Name} {(ei < partName.Length ? partName[ei] : $"부위{ei + 1}")} {f} → {t}"; }
                            }
                    }
                    if (bestD == null || bestD.Mean <= cur.Mean * 1.001)
                    {
                        log?.Add($"[처치 확정] {round}회차: 후보 {tried}개 — 평균이 더 오르는 이동 없음 ({clock.Elapsed.TotalMinutes:F1}분)");
                        break;
                    }
                    bestA.Tier--; bestB.Tier++;
                    log?.Add($"[처치 확정] {round}회차 채택: {bestDesc} 1티어 — 평균 {cur.Mean:N0} → {bestD.Mean:N0} (하위10% {cur.P10:N0} → {bestD.P10:N0}, {tries}판 기대 {cur.BestOfN:N0} → {bestD.BestOfN:N0}) · 후보 {tried}개 ({clock.Elapsed.TotalMinutes:F1}분)");
                    cur = bestD;
                }
            }
            for (int round = 1; round <= maxRounds; round++)
            {
                ScoreDist bestD = null; Models.SubStatSlot bestA = null, bestB = null; string bestDesc = null;
                int tried = 0;
                foreach (var h in dealers)
                {
                    var eqs = h.Equipment.GetEquipments().ToList();
                    for (int ei = 0; ei < eqs.Count; ei++)
                        foreach (var (f, t) in pairs)
                        {
                            var a = eqs[ei].SubSlots.FirstOrDefault(x => x.StatName == f && x.Tier > 1);
                            var b = eqs[ei].SubSlots.FirstOrDefault(x => x.StatName == t && x.Tier < 6);
                            if (a == null || b == null) continue;
                            a.Tier--; b.Tier++;
                            var d = ScoreDistribution(config, party, formation, plan, samples, tries);
                            a.Tier++; b.Tier--;
                            tried++;
                            if (bestD == null || d.BestOfN > bestD.BestOfN)
                            { bestD = d; bestA = a; bestB = b; bestDesc = $"{h.Character.Name} {(ei < partName.Length ? partName[ei] : $"부위{ei + 1}")} {f} → {t}"; }
                        }
                }
                if (bestD == null || bestD.BestOfN <= cur.BestOfN * 1.0003)
                {
                    log?.Add($"[{tries}판 기대] {round}회차: 후보 {tried}개 — 더 오르는 이동 없음 ({clock.Elapsed.TotalMinutes:F1}분)");
                    break;
                }
                // 확인: 고른 이동을 다른 추첨 시드·4배 표본으로 다시 잰다. 후보 수십 개 중 최고를 고르면 표본 잡음이 좋게 나온 쪽이
                //   뽑혀 정점을 지나치기 쉽다(2026-11-24: 300판 탐색이 치확 77%까지 내렸는데 2000판으로는 85%가 더 높았다).
                var chkCur = ScoreDistribution(config, party, formation, plan, samples * 4, tries, 500_000);
                bestA.Tier--; bestB.Tier++;
                var chkNew = ScoreDistribution(config, party, formation, plan, samples * 4, tries, 500_000);
                if (chkNew.BestOfN <= chkCur.BestOfN * 1.0003)
                {
                    bestA.Tier++; bestB.Tier--;
                    log?.Add($"[{tries}판 기대] {round}회차: {bestDesc} — 확인 표본({samples * 4}판)에서 {chkCur.BestOfN:N0} → {chkNew.BestOfN:N0}로 오르지 않아 멈춤 ({clock.Elapsed.TotalMinutes:F1}분)");
                    break;
                }
                log?.Add($"[{tries}판 기대] {round}회차 채택: {bestDesc} 1티어 — {tries}판 기대 {cur.BestOfN:N0} → {bestD.BestOfN:N0} (평균 {cur.Mean:N0} → {bestD.Mean:N0}, 하위10% {bestD.P10:N0}) · 후보 {tried}개 ({clock.Elapsed.TotalMinutes:F1}분)");
                cur = bestD;
            }
            return (before, cur);
        }

        /// <summary>두 빌드 비교(탐색의 채택 기준과 동일: 랭크 점수 우선, 동률이면 실제 점수).</summary>
        public static bool IsBetterBuild(double total, double rank, double bestTotal, double bestRank)
            => IsBetterPick(total, rank, bestTotal, bestRank);

        /// <summary>
        /// 장비 미지정 영웅에게 최적 장비 장착. 영웅별로 허용 세트마다 후보(메인·부옵 프록시 최적)를 만들고,
        /// 그 세트 선택을 공성전 풀시뮬 팀 점수(고정 시드·기본 진형, 좌표상승)로 비교해 정한다.
        /// </summary>
        private List<string> EquipCandidates(SiegeOptimizerConfig config)
        {
            var log = new List<string>();
            var boss = ResolveBoss(config.SiegeStage);
            if (boss == null) return log;

            var optimizer = new EquipmentOptimizer { JointAccessory = config.CoordinateAscentGear };
            var targets = config.FixedMembers.Concat(config.Candidates).Where(bc => bc != null && bc.Equipment == null).ToList();
            var team = config.FixedMembers.Concat(config.Candidates).ToList();   // 풀시뮬 평가 팀

            // 1) 영웅별 세트 후보 생성 (4세트 + 2+2세트, 메인·부옵은 프록시 데미지로 최적). 기준선 = 첫 후보.
            var cands = new Dictionary<BattleCharacter, List<(EquipSetConfig Set, EquipmentLoadout Lo)>>();
            // 딜러별 풀파티 버스트 크리/약점 floor (SoloConfig엔 파티버프가 없으므로 풀팀에서 따로 계산해 주입)
            // FloorFirstGear OFF면 default(0,0) → 기존 동작 그대로(회귀 없음).
            (double Cri, double Wek) Floor(BattleCharacter bc) =>
                config.FloorFirstGear ? optimizer.PartyBuffCritWeak(team, team.IndexOf(bc), bc.Character.Type) : default;

            // 강제 옵션을 GearConstraints에 반영하는 헬퍼 — BuildSetCandidates와 OptimizeForSetFull에서 공통 사용.
            GearConstraints GcForChar(BattleCharacter bc)
            {
                var gc = GetGearConstraints(bc, config.SiegeStage, config.UnconstrainedGear);
                if (config.ForcedSetByCharId != null && bc.Character != null
                    && config.ForcedSetByCharId.TryGetValue(bc.Character.Id, out var fs)
                    && !string.IsNullOrEmpty(fs))
                {
                    gc = new GearConstraints
                    {
                        AllowedSets = new[] { fs },
                        WeaponMains = gc?.WeaponMains, ArmorMains = gc?.ArmorMains, SubOptions = gc?.SubOptions,
                    };
                }
                if (config.ForcedMainByCharId != null && bc.Character != null
                    && config.ForcedMainByCharId.TryGetValue(bc.Character.Id, out var fm))
                {
                    gc = new GearConstraints
                    {
                        AllowedSets = gc?.AllowedSets,
                        WeaponMains = string.IsNullOrEmpty(fm.WeaponMain) ? gc?.WeaponMains : new[] { fm.WeaponMain },
                        ArmorMains = string.IsNullOrEmpty(fm.ArmorMain) ? gc?.ArmorMains : new[] { fm.ArmorMain },
                        SubOptions = gc?.SubOptions,
                    };
                }
                return gc;
            }

            foreach (var bc in targets)
            {
                cands[bc] = optimizer.BuildSetCandidates(bc, SoloConfig(config, boss, bc), 0, GcForChar(bc), Floor(bc));
                if (cands[bc].Count > 0) bc.Equipment = cands[bc][0].Lo;
            }

            // 2) 좌표상승: 영웅별로 각 세트 후보를 풀시뮬 팀 점수(고정 시드·기본 진형)로 비교해 최적 세트 선택
            //   GearEvalRotation 등록 시 그 정렬 로테로 평가 → 버프-캡 스탯이 치피/공%로 자동 재배분(메인옵 포함).
            double FullScore()
            {
                // 기어평가 진형·후열(최종 정합용). 기본은 "기본 진형"·전부 전열(기존 동작).
                if (config.GearEvalBackRow != null)
                    foreach (var t in team)
                        t.IsBackPosition = t.Character != null && config.GearEvalBackRow.Contains(t.Character.Name);
                var sc = BuildSimConfig(config, team, config.GearEvalFormation ?? "기본 진형");
                if (config.GearEvalRotation != null && config.GearEvalRotation.Count > 0)
                    sc.RotationPlan = config.GearEvalRotation;
                return new SiegeBattleSimulator(GearCompareSeed).Simulate(sc).TotalScore;
            }

            // [허수아비 딜러 기어] 딜러 판별 + 대표 넉 + 허수아비 단타 DPS (스쿼드 풀버프 + 보스 HP0=잃은체력 최대).
            bool IsDealerChar(BattleCharacter b) => config.DummyGearForDealers && b.Character != null
                && (b.Character.Type == "공격형" || b.Character.Type == "마법형" || b.Character.Type == "만능형");
            // 넉 = 최대 배율이 아니라 ★최대 실제 허수아비 단타로 선정 — 죽음의무도(배율 낮아도 잃은체력 조건 260%·
            //   타수)처럼 S2가 메인딜인 경우를 올바로 잡는다. 스쿼드 풀버프+보스HP0 기준.
            Skill DealerNuke(BattleCharacter b)
            {
                Skill nuke = null; double best = -1;
                foreach (var sk in b.Character.Skills ?? Enumerable.Empty<Skill>())
                {
                    if (sk.SkillType == SkillType.Normal || sk.SkillType == SkillType.Normal2 || (sk.IsAwakenOnly && !b.IsAwakened)) continue;
                    double d = DummyScore(b, sk);
                    if (d > best) { best = d; nuke = sk; }
                }
                return nuke;
            }
            double DummyScore(BattleCharacter b, Skill nuke)
            {
                if (config.GearEvalBackRow != null)
                    foreach (var t in team)
                        t.IsBackPosition = t.Character != null && config.GearEvalBackRow.Contains(t.Character.Name);
                var dsc = BuildSimConfig(config, team, config.GearEvalFormation ?? "기본 진형");
                return new SiegeBattleSimulator(GearCompareSeed).EvaluateDummyNuke(dsc, team.IndexOf(b), nuke);
            }

            foreach (var bc in targets)
            {
                // [허수아비] 딜러는 세트·메인부옵·장신구·전용을 허수아비 단타 DPS로 전수탐색 (4세트 한정 v1).
                //   풀버프가 치확/약확 캡을 직접 반영 → Floor 프록시 불필요(default). 탱·서포터는 아래 기존 경로.
                if (IsDealerChar(bc))
                {
                    var nuke = DealerNuke(bc);
                    if (nuke != null)
                    {
                        var allowed = GcForChar(bc)?.AllowedSets ?? new[] { "복수자", "암살자", "추적자", "선봉장" };
                        EquipmentLoadout best = null; double bestS = -1; string bestSet = null; var per = new List<string>();
                        foreach (var setCombo in EquipmentOptimizer.BuildSetCombos(allowed))   // 4세트 + 2+2세트
                        {
                            var lo = optimizer.OptimizeForSetFull(bc, SoloConfig(config, boss, bc), 0, setCombo,
                                GcForChar(bc), l => { bc.Equipment = l; return DummyScore(bc, nuke); });
                            if (lo == null) continue;
                            bc.Equipment = lo; double s = DummyScore(bc, nuke);
                            per.Add($"{setCombo.Description}={s:N0}");
                            if (s > bestS) { bestS = s; best = lo; bestSet = setCombo.Description; }
                        }
                        if (best != null) bc.Equipment = best;
                        log.Add($"[{bc.Character.Name}] 세트 선택(허수아비 {nuke.Name} 단타 {bestS:N0}): {bestSet}  ← {string.Join(" / ", per)}");
                        log.Add(FormatGear(bc));
                        continue;
                    }
                }

                var list = cands[bc];
                var chosenSet = list.Count > 0 ? list[0].Set : null;
                if (config.QuickGear) { log.Add(FormatGear(bc)); continue; }   // 스크리닝: 프록시 1순위 그대로
                // [인게임 버프 타게팅 + 정렬 로테 평가(2패스)] 4세트 후보는 메인·부옵·장신구를 풀시뮬로 다시 맞춘 뒤 비교한다.
                //   세트 후보마다 프록시 부옵이 달라 공격력이 몇십 차이 나는데, "공격력 최고 아군" 버프(비스킷 장비 강화)는
                //   그 차이로 수령자가 바뀐다 → 세트 효과가 아니라 공격력 순서 사고로 점수가 갈렸다
                //   (2026-11-19 수요일 쥬리 편성: 나타 복수자 6.37M vs 추적자 8.96M — 실제론 복수자가 +1.7M).
                bool refineEachSet = config.InGameBuffTargeting
                    && config.GearEvalRotation != null && config.GearEvalRotation.Count > 0;
                bool chosenRefined = false;
                if (list.Count > 1)
                {
                    EquipmentLoadout bestLo = bc.Equipment; double bestScore = -1;
                    var perSet = new List<string>();
                    foreach (var (setCombo, lo) in list)
                    {
                        var cand = lo; bool refined = false;
                        if (refineEachSet && (setCombo.Description ?? "").Contains("4세트"))
                        {
                            var r = optimizer.OptimizeForSetFull(bc, SoloConfig(config, boss, bc), 0, setCombo,
                                GcForChar(bc), l => { bc.Equipment = l; return FullScore(); }, Floor(bc));
                            if (r != null) { cand = r; refined = true; }
                        }
                        bc.Equipment = cand;
                        double sc = FullScore();
                        perSet.Add($"{setCombo.Description}={sc:N0}{(refined ? "*" : "")}");
                        if (sc > bestScore) { bestScore = sc; bestLo = cand; chosenSet = setCombo; chosenRefined = refined; }
                    }
                    bc.Equipment = bestLo;
                    log.Add($"[{bc.Character.Name}] 세트 선택(풀시뮬{(refineEachSet ? ", *=부옵 재최적화 후" : "")}): {chosenSet?.Description}  ← {string.Join(" / ", perSet)}");
                }

                // 메인·부옵·장신구도 풀시뮬 점수로 재최적화 (선택된 세트 안에서, 강제 옵션 반영)
                if (chosenSet != null && !chosenRefined)
                {
                    var refined = optimizer.OptimizeForSetFull(bc, SoloConfig(config, boss, bc), 0, chosenSet,
                        GcForChar(bc), lo => { bc.Equipment = lo; return FullScore(); }, Floor(bc));
                    if (refined != null) bc.Equipment = refined;
                }
                log.Add(FormatGear(bc));
            }

            // 3) 전용무기 조율 4슬롯 탐색 (전설 가정) — 기어 확정 후 영웅별 그리디(풀시뮬 점수).
            if (config.SearchExclusiveWeapon)
            {
                foreach (var bc in targets)
                {
                    if (bc.Character == null) continue;
                    bool magic = bc.Character.AttackType == AttackType.Magic;
                    // 딜러(공격/마법/만능형) = 공격조율만. 지원/방어형만 생존조율 후보 포함.
                    bool isDealer = bc.Character.Type is "공격형" or "마법형" or "만능형";
                    // [허수아비] 딜러 전용조율도 허수아비 단타 DPS로 (탱·서포터는 FullScore).
                    var dummyNuke = IsDealerChar(bc) ? DealerNuke(bc) : null;
                    ExclusiveWeapon bestW = bc.Character.ExclusiveWeapon; double bestS = -1;
                    foreach (var w in ExclusiveTuningCandidates(magic, bc.Character.Id, isDealer))
                    {
                        bc.Character.ExclusiveWeapon = w;
                        double s = dummyNuke != null ? DummyScore(bc, dummyNuke) : FullScore();
                        if (s > bestS) { bestS = s; bestW = w; }
                    }
                    bc.Character.ExclusiveWeapon = bestW;
                    log.Add($"[{bc.Character.Name}] 전용조율: {DescribeTuning(bestW)}");
                }
            }
            return log;
        }

        /// <summary>
        /// [반사실 확인용] 스킬 순서를 고정한 채 생존 반지 → 생존 장비 후처리만 다시 돌린다(로테 재탐색 없음).
        ///   "이 순서로 바꾸면 딜은 오르는데 지금 장비로는 죽는다"를 공정하게 비교하려면 그 순서에 맞춘 생존 장비가 필요하다.
        ///   party의 장비·장신구를 직접 고친다(호출부가 필요하면 스냅샷·복원). party는 진형 번호 순, IsBackPosition이 맞춰져 있어야 한다.
        ///   주의: 지금 장비에서 **죽는 영웅에게 생존을 더하기만** 한다 — 새 순서에서 필요 없어진 생존 옵션을 공격으로 되돌리지는 않으므로
        ///   새 순서 쪽에 불리한(하한) 비교다.
        /// </summary>
        public SiegeBattleResult RefitSurvival(SiegeOptimizerConfig config, List<BattleCharacter> party, string formation,
            List<RotationDecision> plan, List<string> log)
        {
            int mask = 0;
            for (int i = 0; i < party.Count; i++) if (party[i].IsBackPosition) mask |= 1 << i;
            var start = ScoreOnPlan(config, party, formation, plan);
            var best = new SiegeOptimizerResult
            {
                BestParty = party, BestFormation = formation, BestMask = mask, BestRotationPlan = plan,
                BestScore = start.TotalScore, BestRankScore = start.RankScore, BestResult = start,
            };
            bool opt = config.OptimizeRotation;
            config.OptimizeRotation = false;   // 순서 고정 — 생존 장비 채택 뒤의 로테 재탐색을 끈다
            try
            {
                if (config.EnableSurvivalRings) ApplySurvivalRings(config, best);
                ApplySurvivalGear(config, best, party.ToHashSet());
            }
            finally { config.OptimizeRotation = opt; }
            log?.AddRange(best.GearLog);
            return ScoreOnPlan(config, party, formation, plan);
        }

        /// <summary>
        /// 생존반지 후처리 — 최종 best config(진형·자리·로테이션 고정)에서 죽는(부활 못 한) 캐릭에
        /// 권능/부활/불사 반지를 같은 조건으로 재시뮬해 비교, 점수 개선 시 채택한다.
        /// 사망캐 게이팅 + 캐스케이드(한 명 살리면 새로 죽는 캐릭) 대응으로 반복(상한 5). 매 회 최선의
        /// (캐릭×반지) 1개만 그리디 채택. 스탯(등급/메인/부옵)은 기존 장신구 그대로, 생존효과만 부여.
        /// </summary>
        /// <returns>생존반지를 1개 이상 채택했으면 true (호출부가 로테 재최적화 트리거).</returns>
        private bool ApplySurvivalRings(SiegeOptimizerConfig config, SiegeOptimizerResult best)
        {
            // ScoreOnPlan 경유 — 페널티 + N시드 평균을 채택 판정과 동일 기준으로 맞춘다. 옛 인라인 config는
            //   AllyDeathPenalty를 빼먹어 RankScore=TotalScore가 됐고, 그 결과 ① "딜을 조금 낮추고 생존을
            //   얻는 반지"가 절대 채택되지 않았으며(생존 우선 철학이 무력화) ② 무페널티 RankScore로
            //   best.BestRankScore를 덮어써 최종 후보 선정이 페널티 유/무가 섞인 비대칭 비교가 됐다.
            SiegeBattleResult SimBest() =>
                ScoreOnPlan(config, best.BestParty, best.BestFormation, best.BestRotationPlan);

            var ringed = new HashSet<BattleCharacter>();
            for (int guard = 0; guard < 5; guard++)
            {
                var cur = SimBest();
                // 반지 후보 = 첫 시드(777) 사망자. (전 시드 사망자로 넓히는 DyingHeroes 게이팅은 2026-11-17 일요일 실험에서
                //   좌표상승 경로가 바뀌어 9.40M→9.26M·사망 0.56→2.25로 악화 — 기본 미적용. 실험 플래그로만.)
                var dyers = config.SurvivalAllSeedGating ? DyingHeroes(cur)
                    : cur.CharacterResults.Where(c => c.Died).Select(c => c.CharacterName).ToHashSet();
                if (dyers.Count == 0) break;

                // 채택 기준 생존(RankScore) 우선(동률 시 raw) — 사망을 막으면 rank +20만이라 raw를 약간
                //   낮추는 반지도 채택될 수 있다(생존 우선 철학). 표시는 실제 딜(TotalScore).
                BattleCharacter pick = null; Accessory pickAcc = null;
                double pickRank = cur.RankScore; double pickTotal = cur.TotalScore;
                foreach (var bc in best.BestParty)
                {
                    if (bc.Character == null || bc.Equipment?.Accessory == null) continue;
                    if (ringed.Contains(bc) || !dyers.Contains(bc.Character.Name)) continue;
                    var orig = bc.Equipment.Accessory;
                    foreach (var ring in SurvivalRingCandidates(orig))
                    {
                        bc.Equipment.Accessory = ring;
                        var rr = SimBest();
                        if (IsBetterPick(rr.TotalScore, rr.RankScore, pickTotal, pickRank)) { pickRank = rr.RankScore; pickTotal = rr.TotalScore; pick = bc; pickAcc = ring; }
                    }
                    bc.Equipment.Accessory = orig;   // 원복 (채택은 1회 1개만)
                }

                if (pick == null) break;             // 개선되는 생존반지 없음 → 종료
                double before = cur.TotalScore;
                pick.Equipment.Accessory = pickAcc;
                ringed.Add(pick);
                best.GearLog.Add($"[{pick.Character.Name}] 생존반지 채택: {pickAcc.RingName} (사망→생존, 팀점수 {before:N0}→{pickTotal:N0})");
            }

            if (ringed.Count > 0)
            {
                var final = SimBest();
                best.BestScore = final.TotalScore;
                best.BestRankScore = final.RankScore;
                best.BestResult = final;
            }
            return ringed.Count > 0;
        }

        /// <summary>
        /// 생존 장비 후처리 — 최종 config(진형·자리·로테 고정)에서 평가 시드 중 한 번이라도 죽는 자동장착 영웅에게
        /// 생존 옵션을 연 장비를 재탐색해, 채택 기준(ScoreOnPlan: N시드 평균·사망 페널티)이 오를 때만 채택한다.
        ///
        /// 왜 후처리인가: 기어 선정(EquipCandidates.FullScore)은 단일 시드·TotalScore라 "다른 시드에서 죽는다"를
        /// 못 보고, GetGearConstraints는 딜러 타입(공·마·만능)에 생존 옵션 후보 자체를 주지 않는다. 그래서 실질
        /// 서포터인 딜러 타입(일요일 미호: 기여 5%)이 유리몸 딜 세팅으로 죽어도 고칠 방법이 없었다.
        /// 여기선 타입을 보지 않고 "죽는가 + 살리면 기대 점수가 오르는가"만 본다(사망 없으면 no-op).
        ///
        /// 탐색: 세트 {현재, 수문장4, 현재무기세트2+수문장2, 현재무기세트2+성기사2} × 무기메인 {현재, 생명력%}
        ///       × 방어구메인 {현재, 생명력%, 방어력%, 받피감%} × 부옵(기존 허용 + 생명력%·방어력%·막기확률%) 그리디.
        ///       장신구는 고정(약확 메인·권능 반지 보존).
        /// </summary>
        private void ApplySurvivalGear(SiegeOptimizerConfig config, SiegeOptimizerResult best, HashSet<BattleCharacter> autoEquipped)
        {
            var boss = ResolveBoss(config.SiegeStage);
            if (boss == null || autoEquipped.Count == 0) return;
            for (int i = 0; i < best.BestParty.Count; i++)
                best.BestParty[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;

            SiegeBattleResult SimBest() =>
                ScoreOnPlan(config, best.BestParty, best.BestFormation, best.BestRotationPlan);

            var optimizer = new EquipmentOptimizer();
            var tried = new HashSet<BattleCharacter>();
            bool adopted = false;
            for (int guard = 0; guard < 4; guard++)
            {
                var cur = SimBest();
                // 가장 자주 죽는 영웅부터 (캐스케이드: 한 명 살리면 다른 영웅이 대신 죽을 수 있어 반복).
                var bc = best.BestParty
                    .Where(p => p.Character != null && p.Equipment != null && autoEquipped.Contains(p) && !tried.Contains(p))
                    .Select(p => (P: p, N: DeathSeeds(cur, p.Character.Name)))
                    .Where(x => x.N > 0).OrderByDescending(x => x.N).Select(x => x.P).FirstOrDefault();
                if (bc == null) break;
                tried.Add(bc);

                var orig = bc.Equipment;
                var eqs = orig.GetEquipments().ToList();
                string wSet = eqs.FirstOrDefault(e => e.Slot == "무기")?.SetName;
                string aSet = eqs.FirstOrDefault(e => e.Slot == "방어구")?.SetName;
                string wMain = eqs.FirstOrDefault(e => e.Slot == "무기")?.MainStatName ?? "공격력%";
                string aMain = eqs.FirstOrDefault(e => e.Slot == "방어구")?.MainStatName ?? "공격력%";
                if (wSet == null || aSet == null) continue;

                var sets = new List<EquipSetConfig>
                {
                    new() { WeaponSetName = wSet, ArmorSetName = aSet, Is4Set = wSet == aSet, Description = wSet == aSet ? $"{wSet} 4세트" : $"{wSet} 2 + {aSet} 2" },
                };
                void AddSet(string w, string a)
                {
                    if (sets.Any(x => x.WeaponSetName == w && x.ArmorSetName == a)) return;
                    sets.Add(new EquipSetConfig { WeaponSetName = w, ArmorSetName = a, Is4Set = w == a, Description = w == a ? $"{w} 4세트" : $"{w} 2 + {a} 2" });
                }
                AddSet("수문장", "수문장");
                AddSet(wSet, "수문장");
                AddSet(wSet, "성기사");

                var baseGc = GetGearConstraints(bc, config.SiegeStage, config.UnconstrainedGear);
                var gc = new GearConstraints
                {
                    WeaponMains = new[] { wMain, "생명력%" }.Distinct().ToArray(),
                    ArmorMains = new[] { aMain, "생명력%", "방어력%", "받피감%" }.Distinct().ToArray(),
                    SubOptions = (baseGc?.SubOptions ?? new string[0]).Concat(new[] { "생명력%", "방어력%", "막기확률%" }).Distinct().ToArray(),
                };

                // 스코어러 = 채택 기준과 같은 N시드 평균 RankScore (사망의 딜 손실·페널티가 그대로 반영).
                int evals = 0;
                double Score(EquipmentLoadout lo)
                {
                    evals++;
                    bc.Equipment = lo;
                    return SimBest().RankScore;
                }

                EquipmentLoadout pick = null; string pickSet = null;
                double pickRank = cur.RankScore, pickTotal = cur.TotalScore;
                var solo = SoloConfig(config, boss, bc);
                foreach (var set in sets)
                {
                    var lo = optimizer.OptimizeMainsSubsFixedAccessory(bc, solo, 0, set, gc, Score, orig.Accessory);
                    if (lo == null) continue;
                    bc.Equipment = lo;
                    var r = SimBest();
                    if (IsBetterPick(r.TotalScore, r.RankScore, pickTotal, pickRank))
                    { pickRank = r.RankScore; pickTotal = r.TotalScore; pick = lo; pickSet = set.Description; }
                }
                bc.Equipment = pick ?? orig;

                int beforeN = DeathSeeds(cur, bc.Character.Name);
                if (pick == null)
                {
                    best.GearLog.Add($"[{bc.Character.Name}] 생존장비 후처리: 채택 없음 — {cur.EvalSeedCount}시드 중 {beforeN}시드 사망이지만 생존 옵션으로 기대 점수가 오르지 않음 (평가 {evals:N0}회)");
                    continue;
                }
                var after = SimBest();
                adopted = true;
                best.GearLog.Add($"[{bc.Character.Name}] 생존장비 채택: {pickSet} (사망 {beforeN}→{DeathSeeds(after, bc.Character.Name)}/{after.EvalSeedCount}시드, 팀점수 {cur.TotalScore:N0}→{after.TotalScore:N0}, 평가 {evals:N0}회) — 아래가 최종 장비");
                best.GearLog.Add(FormatGear(bc));
            }

            if (!adopted) return;
            var final = SimBest();
            best.BestScore = final.TotalScore;
            best.BestRankScore = final.RankScore;
            best.BestResult = final;
            // 생존으로 열린 로테 재탐색(무회귀) — 자기 플랜도 후보라 퇴보 없음.
            if (config.OptimizeRotation)
                ReoptimizeRotationAfterRings(config, best, new List<List<RotationDecision>>());
        }

        /// <summary>
        /// 생존반지 채택 後 로테이션 재최적화 — 반지가 살린 캐릭의 버프 유지로 더 높은 로테가 가능해진다.
        /// 반지-장착 best config에서 (1) 빔 재탐색 + (2) 기존 crossPlans 재평가 → 가장 높은 로테로 갱신(무회귀).
        /// 자기 플랜(현 BestRotationPlan)도 후보에 포함해 절대 퇴보하지 않게 한다.
        /// </summary>
        private void ReoptimizeRotationAfterRings(SiegeOptimizerConfig config, SiegeOptimizerResult best,
            List<List<RotationDecision>> crossPlans)
        {
            // 자리 재적용 (team은 공유·변형 객체).
            for (int i = 0; i < best.BestParty.Count; i++)
                best.BestParty[i].IsBackPosition = (best.BestMask & (1 << i)) != 0;

            // (1) 반지-장착 config에서 빔 재탐색 — 생존이 열어준 새 로테 공간 탐색.
            var beam = new RotationBeamSearch(GearCompareSeed).Search(
                BuildSimConfig(config, best.BestParty, best.BestFormation),
                config.RotationBeamWidth, config.RotationMaxDepth, config.CounterattackSearchSeeds);

            // (2) 후보 플랜 = 새 빔 + 기존 crossPlans + 현 채택 플랜. 반지-장착 config로 동일 시드 재평가.
            var candPlans = new List<List<RotationDecision>>();
            if (beam.Plan != null && beam.Plan.Count > 0) candPlans.Add(beam.Plan);
            if (beam.RankPlan != null && beam.RankPlan.Count > 0) candPlans.Add(beam.RankPlan);
            candPlans.AddRange(crossPlans);
            if (best.BestRotationPlan != null && best.BestRotationPlan.Count > 0) candPlans.Add(best.BestRotationPlan);

            double before = best.BestScore;
            foreach (var plan in candPlans)
            {
                var r = ScoreOnPlan(config, best.BestParty, best.BestFormation, plan);
                if (IsBetterPick(r.TotalScore, r.RankScore, best.BestScore, best.BestRankScore))
                {
                    best.BestScore = r.TotalScore;
                    best.BestRankScore = r.RankScore;
                    best.BestResult = r;
                    best.BestRotationPlan = plan;
                }
            }
            if (best.BestScore > before)
                best.GearLog.Add($"[로테 재최적화] 생존반지 後 천장 회수: {before:N0} → {best.BestScore:N0}");
        }

        /// <summary>생존반지 후보 — 반지는 메인옵 자리를 권능 효과가 대신하고 옵션은 부옵 1줄뿐(연습전투 실측).
        /// 기존 장신구의 메인/부옵 중 하나를 부옵으로 남기는 두 후보(같으면 1개). 등급 보너스는 유지.
        /// 공성전은 **권능의 반지만** 탐색한다: 권능은 사망하지 않고(생명력1로) 생존 → 버프 유지.
        /// 부활/불사는 사망 후 부활이라 보유 버프가 해제돼 저딜 서포터 생존 가치가 떨어짐(제외).</summary>
        private static IEnumerable<Accessory> SurvivalRingCandidates(Accessory baseAcc)
        {
            var subs = new[] { baseAcc.MainOption, baseAcc.SubOption }
                .Where(o => !string.IsNullOrEmpty(o) && o != "없음").Distinct().ToList();
            if (subs.Count == 0) subs.Add(null);
            foreach (var sub in subs)
                yield return new Accessory { Grade = baseAcc.Grade, SubOption = sub, RingName = "권능의 반지" };
        }

        /// <summary>전용무기 조율 후보(전설 4슬롯) — 딜러/탱커 공통 소수 조합만(8^4 전수 대신).
        /// 전용장비는 실게임에서 영웅당 1개뿐 → 요일별로 못 바꾼다. 따라서 딜러는 방어조율(탄성·생명력·방어력)을
        /// 후보에서 제외하고 공격조율(모든공격력·피해증폭)만 둔다. 탄성은 적 치확100 구간(토요일 챈슬러 버프)에서만
        /// 작동하는데 그건 비스킷 버프해제로 처리할 기믹이라, 딜러가 탄성을 끼면 상시 딜 손실이 된다(사용자 지적).
        /// 지원/방어형만 생존조율 후보를 갖는다.</summary>
        private static List<ExclusiveWeapon> ExclusiveTuningCandidates(bool magic, int charId, bool isDealer)
        {
            ExclusiveWeapon W(params TuningOption[] opts) => new()
            {
                Name = "조율탐색", OwnerCharacterId = charId, Atk = 247, IsMagic = magic,
                Tuning = opts.Select(o => new TuningSlot { Option = o, Grade = ExclusiveWeaponGrade.전설 }).ToList(),
            };
            var A = TuningOption.모든공격력; var D = TuningOption.피해증폭;
            var T = TuningOption.탄성; var H = TuningOption.생명력; var Df = TuningOption.방어력;
            var cands = new List<ExclusiveWeapon>
            {
                W(A, A, A, A),   // 모든공격력 몰빵
                W(A, A, A, D),
                W(A, A, D, D),
                W(A, D, D, D),
                W(D, D, D, D),   // 피해증폭 몰빵
            };
            if (isDealer) return cands;   // 딜러: 공격조율만 (방어조율은 전용장비 1개 제약상 상시 딜손실)
            // 지원/방어형: 생존조율도 후보
            cands.Add(W(A, A, T, T));   // 공격 + 생존(탄성)
            cands.Add(W(T, T, T, T));   // 생존
            cands.Add(W(H, H, Df, Df)); // 탱커
            return cands;
        }

        /// <summary>조율 구성 요약 문자열.</summary>
        private static string DescribeTuning(ExclusiveWeapon w)
        {
            if (w == null || w.Tuning == null || w.Tuning.Count == 0) return "(없음)";
            return string.Join("+", w.Tuning.GroupBy(t => t.Option)
                .Select(g => $"{g.Key}×{g.Count()}"));
        }

        /// <summary>장비 프록시 평가용 단일 영웅 BattleConfig (R3 보스 타깃).</summary>
        private static BattleConfig SoloConfig(SiegeOptimizerConfig config, Enemy boss, BattleCharacter bc) => new()
        {
            AllyParty = new List<BattleCharacter> { bc },
            TargetEnemy = boss,
            FormationName = "기본 진형",
            AllyPet = config.AllyPet,
            PetStar = config.PetStar,
            PetEnhance = config.PetEnhance,
            PetOptionAtkRate = config.PetOptionAtkRate,
            PetOptionDefRate = config.PetOptionDefRate,
            PetOptionHpRate = config.PetOptionHpRate,
        };

        /// <summary>빔이 고른 로테를 반격 ON(실전·기본 25%)으로 재평가 — 채택 점수 일관성.
        ///   Max(CounterattackSearchSeeds, EvalSeeds)>1이면 N시드 평균(TotalScore·RankScore)으로 — 반격(금요일)·
        ///   아군타겟(일요일 등) RNG 과적합 방지. 시드 GearCompareSeed+s가 _rng 전체(반격+타겟)를 함께 흔든다.
        ///   반환 result는 첫 시드 것(라운드/기여/로테 표시용)에 헤드라인 점수만 평균으로 덮어씀.</summary>
        private static SiegeBattleResult ScoreOnPlan(SiegeOptimizerConfig config, List<BattleCharacter> team,
            string formation, List<RotationDecision> plan)
        {
            var sc = BuildSimConfig(config, team, formation);   // override null = 반격 ON
            sc.RotationPlan = plan;
            int n = System.Math.Max(1, System.Math.Max(config.CounterattackSearchSeeds, config.EvalSeeds));
            if (n <= 1) return new SiegeBattleSimulator(GearCompareSeed).Simulate(sc);
            double sumT = 0, sumR = 0;
            SiegeBattleResult first = null;
            var deathSeeds = new Dictionary<string, int>();
            // 표본 평가: 표시용(기여·라운드)은 기댓값 판 한 번, 점수·사망 시드 수는 추첨 판 n개의 평균.
            bool sampled = config.EvalSampled && !sc.CritSampleSeed.HasValue;
            if (sampled) first = new SiegeBattleSimulator(GearCompareSeed).Simulate(sc);
            for (int s = 0; s < n; s++)
            {
                if (sampled) sc.CritSampleSeed = s + 1;
                var r = new SiegeBattleSimulator(GearCompareSeed + s).Simulate(sc);
                sumT += r.TotalScore; sumR += r.RankScore;
                foreach (var c in r.CharacterResults)
                    if (c.Died) deathSeeds[c.CharacterName] = deathSeeds.GetValueOrDefault(c.CharacterName) + 1;
                if (first != null)   // 생존 여유는 시드 중 가장 나쁜 값으로
                    foreach (var c in r.CharacterResults)
                    {
                        var f = first.CharacterResults.FirstOrDefault(x => x.PartyIndex == c.PartyIndex);
                        if (f == null) continue;
                        f.MinHpPct = System.Math.Min(f.MinHpPct, c.MinHpPct);
                        f.LethalSaves = System.Math.Max(f.LethalSaves, c.LethalSaves);
                    }
                first ??= r;
            }
            first.TotalScore = sumT / n;
            first.RankScore = sumR / n;
            first.DeathSeedCounts = deathSeeds;
            first.EvalSeedCount = n;
            return first;
        }

        /// <summary>평가 시드 중 한 번이라도 죽는 영웅 이름 (N시드 평가면 DeathSeedCounts, 단일 시드면 Died).</summary>
        private static HashSet<string> DyingHeroes(SiegeBattleResult r) =>
            r.DeathSeedCounts != null
                ? r.DeathSeedCounts.Where(kv => kv.Value > 0).Select(kv => kv.Key).ToHashSet()
                : r.CharacterResults.Where(c => c.Died).Select(c => c.CharacterName).ToHashSet();

        private static int DeathSeeds(SiegeBattleResult r, string name) =>
            r.DeathSeedCounts != null ? r.DeathSeedCounts.GetValueOrDefault(name)
                : (r.CharacterResults.Any(c => c.CharacterName == name && c.Died) ? 1 : 0);

        /// <summary>공성전 풀시뮬 SiegeBattleConfig 구성.</summary>
        private static SiegeBattleConfig BuildSimConfig(SiegeOptimizerConfig config, List<BattleCharacter> team, string formation) => new()
        {
            AllyParty = team,
            FormationName = formation,
            SiegeStage = config.SiegeStage,
            AllyPet = config.AllyPet,
            PetStar = config.PetStar,
            PetEnhance = config.PetEnhance,
            PetOptionAtkRate = config.PetOptionAtkRate,
            PetOptionDefRate = config.PetOptionDefRate,
            PetOptionHpRate = config.PetOptionHpRate,
            MaxTurns = config.MaxTurns,
            AllyDeathPenalty = config.AllyDeathPenalty,   // 생존 우선(전멸 빌드 회피) — 보고 점수 불변, RankScore에만 반영
            HighestAtkAllyOrder = config.HighestAtkAllyOrder,
            HighestAtkAllyOverrideCdrOnly = config.HighestAtkAllyOverrideCdrOnly,
            InGameBuffTargeting = config.InGameBuffTargeting,
            HighestAtkBuffGate = config.HighestAtkBuffGate,
            DiagAlliesImmortal = config.DiagAlliesImmortal,
            DiagImmortalAllies = config.DiagImmortalAllies,
            DiagForceCritWeak = config.DiagForceCritWeak,
            DebuffOverwriteOnlyIfLower = config.DebuffOverwriteOnlyIfLower,
            DebuffEqualValueRefreshes = config.DebuffEqualValueRefreshes,
            SampleSingleTarget = config.SampleSingleTarget,
            DiagForceLethal = config.DiagForceLethal,
            CritSampleSeed = config.CritSampleSeed,
            AllyCooldownMargin = config.AllyCooldownMargin,
            EnemyCooldownFromCastStart = config.EnemyCooldownFromCastStart,
            EnemySkill1CooldownFromCastStart = config.EnemySkill1CooldownFromCastStart,
        };

        /// <summary>장착된 장비의 세트·메인옵 값·부옵 값을 사람이 읽기 쉬운 문자열로.</summary>
        private static string FormatGear(BattleCharacter bc)
        {
            var lo = bc.Equipment;
            if (lo == null) return $"{bc.Character.Name}: 장비 없음";

            var sets = lo.GetActiveSets()?.Select(s => $"{s.SetName}{s.PieceCount}");
            var sb = new System.Text.StringBuilder();
            sb.Append($"[{bc.Character.Name}] 세트 {(sets != null ? string.Join("+", sets) : "")}");
            foreach (var e in lo.GetEquipments())
            {
                var subs = e.SubSlots
                    .Where(s => !string.IsNullOrEmpty(s.StatName))
                    .Select(s => $"{s.StatName} {s.DisplayValue}");
                sb.Append($"\n  {e.Name}: 메인 {e.MainStatName} {e.MainStatValue} | 부옵 {string.Join(", ", subs)}");
            }
            // 장신구
            if (lo.Accessory != null)
                sb.Append($"\n  장신구: {(string.IsNullOrEmpty(lo.Accessory.RingName) ? "" : $"《{lo.Accessory.RingName}》 ")}{lo.Accessory.Grade}성 메인 {lo.Accessory.MainOption}{(string.IsNullOrEmpty(lo.Accessory.SubOption) ? "" : $" / 부 {lo.Accessory.SubOption}")}");
            return sb.ToString();
        }

        // 딜러 = 공격형·마법형·만능형 / 딜러제외(서포터·탱커) = 지원형·방어형
        private static bool IsDealer(BattleCharacter bc)
        {
            var t = bc.Character.Type;
            return t == "공격형" || t == "마법형" || t == "만능형";
        }

        /// <summary>
        /// 역할 기반 장비 탐색 제약. 3-tier 분류:
        ///  · 효과적 딜러: DPS 기어
        ///  · 면역/유틸리티(라이언 등 — 면역 패시브 보유 + 효과적 비딜러): 방어 전용 기어 (생존 우선, 죽으면 utility 손실)
        ///  · 서포터/버퍼(비스킷·리나 등): 혼합 (데미지 + 방어)
        /// </summary>
        private static GearConstraints GetGearConstraints(BattleCharacter bc, Stage stage = null, bool unconstrained = false)
        {
            // [실험] 딜러 제약 해제: 전 세트 + 오펜/디펜 광범위 옵션 개방 (옵티마이저 자율 탐색 확인용).
            if (unconstrained && IsEffectiveDealer(bc, stage))
                return new GearConstraints
                {
                    AllowedSets = new[] { "복수자", "암살자", "추적자", "선봉장", "성기사", "수문장" },
                    WeaponMains = new[] { "치명타확률%", "치명타피해%", "공격력%", "약점공격확률%", "생명력%", "방어력%" },
                    ArmorMains = new[] { "공격력%", "생명력%", "방어력%", "받피감%" },
                    SubOptions = new[] { "치명타확률%", "치명타피해%", "약점공격확률%", "공격력%", "공격력", "생명력%", "방어력%", "막기확률%" },
                };
            if (IsEffectiveDealer(bc, stage))
                return new GearConstraints
                {
                    AllowedSets = new[] { "복수자", "암살자", "추적자", "선봉장" },
                    WeaponMains = new[] { "치명타확률%", "치명타피해%", "공격력%", "약점공격확률%" },
                    ArmorMains = new[] { "공격력%" },
                    SubOptions = new[] { "치명타확률%", "치명타피해%", "약점공격확률%", "공격력%", "공격력" },
                };
            // 면역 패시브 보유자(라이언 화상면역 등) — 죽으면 utility(쿨감·면역) 손실이 크므로 방어 전용.
            if (HasImmunityPassive(bc))
                return new GearConstraints
                {
                    AllowedSets = new[] { "수문장", "복수자" },
                    WeaponMains = new[] { "생명력%", "방어력%" },
                    ArmorMains = new[] { "생명력%", "방어력%", "받피감%" },
                    SubOptions = new[] { "생명력%", "방어력%", "생명력", "방어력", "막기확률%" },
                };
            return new GearConstraints
            {
                AllowedSets = new[] { "복수자", "수문장" },
                WeaponMains = new[] { "치명타확률%", "치명타피해%", "공격력%", "약점공격확률%" },
                ArmorMains = new[] { "공격력%", "받피감%" },
                SubOptions = new[] { "치명타확률%", "치명타피해%", "약점공격확률%", "공격력%", "공격력", "생명력%", "방어력%" },
            };
        }

        /// <summary>면역 패시브(StatusImmunity) 보유 여부 — 라이언(화상)·풍연(빙결) 등. 죽으면 효과 손실.</summary>
        private static bool HasImmunityPassive(BattleCharacter bc)
        {
            var passive = bc.Character.Passive;
            if (passive == null) return false;
            bool Has(System.Collections.Generic.IEnumerable<Models.Effects.PersistentEffect> effs) =>
                effs != null && effs.Any(e => e.Type == Models.Effects.PersistentEffectType.Immunity);
            return Has(passive.GetLevelData(bc.IsSkillEnhanced, bc.IsAwakened)?.Effects)
                || Has(passive.GetTranscendBonus(bc.TranscendLevel)?.Effects);
        }

        /// <summary>
        /// 효과적 딜러 판정: 타입이 딜러여도 요일 reduction으로 데미지가 90% 이상 차단되면 유틸 취급.
        /// 예) 라이언(공격형)이 수요일(Phys90) 채용 시 → false → 생존 세팅 탐색.
        /// </summary>
        private static bool IsEffectiveDealer(BattleCharacter bc, Stage stage)
        {
            if (!IsDealer(bc)) return false;
            if (stage == null) return true;
            // 무대의 아무 적이나 골라 reduction 프로필 확인 (요일 reduction은 동일)
            var anyEnemyId = stage.Waves?.FirstOrDefault()?.Enemies?.FirstOrDefault()?.EnemyId ?? 0;
            var enemy = EnemyDb.AllEnemies.FirstOrDefault(e => e.Id == anyEnemyId);
            if (enemy == null) return true;
            double red = bc.Character.AttackType == AttackType.Physical ? enemy.PhysicalReduction : enemy.MagicReduction;
            return red < 90;   // 90% 이상이면 효과적 비딜러
        }

        /// <summary>
        /// 스테이지 마지막 라운드(R3)의 보스 적을 EnemyDb에서 조회 (장비 평가 타깃).
        /// Enemy.IsBoss=true인 적(예: 스파이크)을 우선 — 보스피증(복수자 등)이 평가에 반영되도록.
        /// (룩/챈슬러 친위대는 R3에서 보스 취급이나 Enemy.IsBoss=false라 그대로 쓰면 보스피증이 빠짐.)
        /// </summary>
        private static Enemy ResolveBoss(Stage stage)
        {
            var wave = stage?.Waves?.OrderByDescending(w => w.WaveNumber).FirstOrDefault();
            if (wave?.Enemies == null || wave.Enemies.Count == 0) return null;

            Enemy Lookup(StageEnemy se) => se == null ? null : EnemyDb.AllEnemies.FirstOrDefault(e => e.Id == se.EnemyId);

            // 1순위: StageEnemy.IsBoss이면서 Enemy.IsBoss=true (실제 보스)
            foreach (var se in wave.Enemies.Where(e => e.IsBoss))
            {
                var en = Lookup(se);
                if (en != null && en.IsBoss) return en;
            }
            // 2순위: 보스 취급 적, 3순위: 아무 적
            return Lookup(wave.Enemies.FirstOrDefault(e => e.IsBoss) ?? wave.Enemies.FirstOrDefault());
        }

        /// <summary>pool에서 k개 조합 (C(N,k)). k=0이면 빈 조합 하나.</summary>
        private static IEnumerable<List<BattleCharacter>> Combinations(List<BattleCharacter> pool, int k)
        {
            if (k <= 0) { yield return new List<BattleCharacter>(); yield break; }
            if (pool == null || pool.Count < k) yield break;

            int n = pool.Count;
            var idx = new int[k];
            for (int i = 0; i < k; i++) idx[i] = i;

            while (true)
            {
                yield return idx.Select(i => pool[i]).ToList();

                int p = k - 1;
                while (p >= 0 && idx[p] == n - k + p) p--;
                if (p < 0) yield break;
                idx[p]++;
                for (int i = p + 1; i < k; i++) idx[i] = idx[i - 1] + 1;
            }
        }
    }
}
