using System.Collections.Generic;
using System.Linq;
using GameDamageCalculator.Models;
using GameDamageCalculator.Database;

namespace GameDamageCalculator.Services.BattleEngine
{
    /// <summary>
    /// 공성전 전투 전체 상태 (다중 적 + 라운드/턴/스킬턴/점수).
    /// 단일 보스전 BattleState와 별개의 공성전 전용 상태.
    ///
    /// 핵심 규칙(메모리 siege-simulation-rules):
    /// - 적군은 HP 0이어도 죽지 않음. 라운드 1~3 동안 70턴 누적 데미지 = 점수.
    /// - 70턴은 R1부터 연속 경과. 라운드 전환 시 턴 이어짐. 진입 턴은 0턴(스킬턴, 턴 미소모).
    /// - 선공 = 팀 총 속공치 높은 팀(같으면 랜덤).
    /// </summary>
    public class SiegeBattleState
    {
        // 아군 (기존 CharacterBattleState 재사용)
        public List<CharacterBattleState> AllyStates { get; set; } = new();

        // 현재 라운드의 적들 (다중)
        public List<SiegeEnemyState> Enemies { get; set; } = new();

        // 라운드 (1~3)
        public int CurrentRound { get; set; } = 1;

        // 협공 운 집계 — 시뮬은 협공을 기댓값(피해 × 확률)으로 넣으므로, 실제 판정이 얼마나 흔들릴 수 있는지 따로 센다.
        //   판정 1회: 확률 p로 피해 D → 기댓값 pD, 분산 p(1−p)D². (SiegeBattleResult.Coop* 로 전달)
        public int CoopJudgments { get; set; }
        public double CoopExpectedProcs { get; set; }
        public double CoopExpectedDamage { get; set; }
        public double CoopVariance { get; set; }

        // 누적 턴 (0~70, 라운드 넘어가도 이어짐)
        public int CurrentTurn { get; set; }

        // 누적 경과 시간(초) — 쿨다운 계산용 (행동 소요시간만큼 증가)
        public double ElapsedSeconds { get; set; }

        // 현재 진행 중인 행동이 스킬턴(0턴, 턴 미소모)인지
        public bool IsSkillTurn { get; set; }
        public bool ForceFullBuffUptime { get; set; }   // [진단] 아군 버프 만료 스킵(풀 uptime 실험)
        public List<int> HighestAtkAllyOrder { get; set; }      // "공격력 최고 아군" 순위 강제(AllyParty 인덱스, 앞=1순위). null=DamageWeight 순
        public bool HighestAtkAllyOverrideCdrOnly { get; set; } // 강제를 평타 쿨감에만 적용
        public bool InGameBuffTargeting { get; set; }           // true=시전 순간 현재 공격력 순 / false=DamageWeight 순
        public bool DiagAlliesImmortal { get; set; }            // [진단] 아군 HP 피해 무시(불사)
        public System.Collections.Generic.HashSet<string> DiagImmortalAllies { get; set; }   // 부분 불사(이름)
        public bool DiagForceCritWeak { get; set; }             // [진단] 아군 치명·약점 항상 발동
        public double AllyCooldownMargin { get; set; }          // 아군 스킬 쿨 안전 여유(초)
        public double BasicAttackSeconds { get; set; } = 1.85;  // 평타 1회 소요시간(초) — 값·근거는 SiegeBattleConfig 참조
        public double CoopAttackSeconds { get; set; } = 1.5;    // 협공 1회 연출 시간(초) — SiegeBattleConfig 참조
        public double AllySkill1Seconds { get; set; } = 3.3;
        public double AllySkill2Seconds { get; set; } = 4.25;
        public double EnemySkill1Seconds { get; set; } = 3.1;
        public double EnemySkill2Seconds { get; set; } = 4.0;
        public bool EnemySkillReadyAtTurnStart { get; set; }
        public bool EnemyCooldownFromCastStart { get; set; }
        public bool EnemySkill1CooldownFromCastStart { get; set; }
        // 턴 시작(평타 前) 시점 적 스킬 쿨 스냅샷 (EnemySkillReadyAtTurnStart용). null = 스냅샷 없음(진입 스킬턴 등).
        public Dictionary<(int EnemyId, SkillType Skill), double> EnemyCdAtTurnStart { get; set; }
        public bool OwnCooldownFromCastStart { get; set; }      // 자기 쿨 카운트 시작: true=시전 시작 / false=시전 완료 후
        // [진단] 시간 장부: (턴, 초, 사유, 누적경과) — AdvanceTime 호출마다 기록. null이면 미기록.
        public List<(int Turn, double Sec, string Why, double Elapsed)> TimeLedger { get; set; }
        /// <summary>강제 순위 키(작을수록 우선). 미포함/미지정=int.MaxValue → 기존 DamageWeight 순서로 폴백.</summary>
        public int AtkRankKey(int partyIndex, bool forCdr)
        {
            if (HighestAtkAllyOrder == null || (!forCdr && HighestAtkAllyOverrideCdrOnly)) return int.MaxValue;
            int k = HighestAtkAllyOrder.IndexOf(partyIndex);
            return k < 0 ? int.MaxValue : k;
        }

        // (구) 전역 적 피해 면역 잔여 턴 — 적별 SiegeEnemyState.ImmunityTurns로 이전(per-action 차감). 필드 제거.

        // 선공 여부 (아군이 선공인지)
        public bool AllyFirst { get; set; }

        // 공성전 점수 = 70턴 누적 데미지
        public double TotalScore { get; set; }

        // 라운드별 점수 (집계/표시용)
        public Dictionary<int, double> RoundScore { get; set; } = new();

        // 라운드 구성 (요일별 Stage)
        public Stage SiegeStage { get; set; }

        // 최대 턴 (기본 70)
        public int MaxTurns { get; set; } = 70;

        // 평타 로테이션 순서: 아군 속공 내림차순 + 동속공 시 자리(PartyIndex) 오름차순
        public List<int> AllySpeedOrder { get; set; } = new();
        public int AllyRotationCursor { get; set; }

        // 턴별 행동 로그
        public List<BattleTurnLog> TurnLogs { get; set; } = new();

        // 빔서치: 아군 스킬턴 발생 순서 인덱스 + (기록 모드 시) 각 스킬턴의 행동 후보
        public int AllySkillTurnIndex { get; set; }
        public List<RotationDecisionPoint> DecisionPoints { get; set; } = new();

        /// <summary>
        /// 지정 라운드의 적들을 Stage에서 생성해 Enemies에 채운다.
        /// EnemyId로 EnemyDb에서 Enemy를 조회하고 StageEnemy.Position/IsBoss를 반영한다.
        /// 공성전 적은 장비/버프가 없으므로 스탯은 Enemy.Stats를 그대로 사용.
        /// </summary>
        public void InitializeRound(int round)
        {
            CurrentRound = round;
            Enemies = new List<SiegeEnemyState>();

            var wave = SiegeStage?.Waves?.FirstOrDefault(w => w.WaveNumber == round);
            if (wave == null) return;

            foreach (var se in wave.Enemies)
            {
                var enemy = EnemyDb.AllEnemies.FirstOrDefault(e => e.Id == se.EnemyId);
                if (enemy == null) continue;

                Enemies.Add(new SiegeEnemyState
                {
                    Source = enemy,
                    Position = se.Position,
                    IsBoss = se.IsBoss,
                    CurrentHp = enemy.Stats.Hp,
                    MaxHp = enemy.Stats.Hp,
                    FinalAtk = enemy.Stats.Atk,
                    FinalDef = enemy.Stats.Def,
                    FinalSpd = enemy.Stats.Spd,
                });
            }
        }

        /// <summary>현재 라운드의 적 스킬 우선순위 (StageWave.SkillPriority).</summary>
        public List<SiegeSkillOrder> CurrentSkillPriority
            => SiegeStage?.Waves?.FirstOrDefault(w => w.WaveNumber == CurrentRound)?.SkillPriority
               ?? new List<SiegeSkillOrder>();

        /// <summary>살아있는(=행동 가능한) 적. 공성전은 HP0이어도 죽지 않으므로 전부 반환.</summary>
        public IEnumerable<SiegeEnemyState> ActiveEnemies => Enemies;

        /// <summary>아군 총 속공치 합 (선공 판정용).</summary>
        public double AllyTotalSpd => AllyStates.Sum(a => a.FinalSpd);

        /// <summary>적 총 속공치 합 (선공 판정용).</summary>
        public double EnemyTotalSpd => Enemies.Sum(e => e.FinalSpd);
    }

    /// <summary>
    /// 공성전 적 1마리의 전투 상태. 영웅처럼 스킬/쿨다운/효과를 가진다.
    /// 공성전 적은 HP가 0이어도 죽지 않으므로 CurrentHp는 음수까지 허용(데미지 누적용).
    /// </summary>
    public class SiegeEnemyState
    {
        public Enemy Source { get; set; }

        // 진형 자리 (1~5). 타겟팅 앞열 판정·동속공 행동 순서 기준.
        public int Position { get; set; }

        // 이 라운드에서 보스 취급 (R3 등). 약점공격 대상은 항상 보스.
        public bool IsBoss { get; set; }

        // HP (0 이하여도 사망하지 않음 — 데미지만 누적 점수로 집계)
        public double CurrentHp { get; set; }
        public double MaxHp { get; set; }

        // 보호막 (대체 HP). >0이면 아군 피해를 흡수하며 그 피해는 점수 미집계. 방어력 0 취급(피해 풀 적용).
        // 버프해제(BuffDispel)로 즉시 제거 가능. 보스 스킬(예: 루디 방어 준비)로 생성, 지속턴 경과 시 소멸.
        public double Shield { get; set; }
        public int ShieldTurns { get; set; }
        // 보호막 버프가 동반하는 받는 피해 감소 %(루디 방어 준비 = 10%). ShieldTurns>0인 동안 이 적이 받는
        //   모든 피해를 곱연산 감소(대체HP 흡수와 별개·점수에 직접 영향). 보호막 소멸(버프해제/만료) 시 0으로.
        public double ShieldDmgRdc { get; set; }

        // 링크 (루디 「방어 준비」 → 보스측 모든 적에게 링크[5턴]). 링크된 적은 받는 피해 LinkDmgRdc% 감소.
        //   (원문: 링크된 아군의 피해를 균등 분배 + 10% 감소. R3 3인기는 3명을 동시에 맞혀 분배는 점수 무관 → 감소만 모델.)
        //   2026-10 연습전투 실측: 링크 아이콘이 룩·챈슬러에도 붙고, 비스킷 리프어택이 3명 링크 + 루디 보호막 모두 해제.
        //   지속턴은 이 적의 행동마다 1 감소(per-action, ShieldTurns와 동일 규칙).
        public int LinkTurns { get; set; }
        public double LinkDmgRdc { get; set; }

        // 적 처치 시 피해 무효화 잔여 횟수 (델론즈 「죽음의 경계」: 아군 사망 시 4회 부여).
        //   >0이면 아군 직격을 무효(점수 미집계)·1 차감. DoT는 무효지만 차감 안 함.
        public int NullifyHitsRemaining { get; set; }

        // 실명 잔여 (라이언 강자사냥 등 아군이 부여): >0이면 이 적의 기본공격이 반드시 빗나감(스킬은 적중).
        //   기본공격 1회당 1 차감(per-action 모델 — 적 기본공격만 실명을 소모·영향받음).
        public int BlindTurnsRemaining { get; set; }

        // 적 진영 버프 (예: 토요일 챈슬러 분쇄 → 스파이크 혹한의 기운/숨결: 치확100·치피+500[5턴]).
        //   이 적이 아군을 공격할 때 치확/치피 등에 가산. EnemyBuffTurns>0 동안 유효. 비스킷 리프어택 등 버프해제로 즉시 제거.
        //   미해제 시 치명타 학살 → 아군 전멸 유도(필수 버프해제 기믹). 이 적이 행동(기본공격)할 때마다 1턴 차감.
        public BuffSet EnemyBuff { get; set; }
        public int EnemyBuffTurns { get; set; }
        public bool HasEnemyBuff => EnemyBuff != null && EnemyBuffTurns > 0;

        // 피해 면역 잔여 턴 (화 R3 룩 스킬: 「모든 아군(보스측) 피해 면역[2턴]」 → 적 전체에 부여). >0이면 이 적이 받는 피해 0.
        //   「[2턴]」 턴제 버프 → 미호 교만(턴제 버프 감소)으로는 해제 가능. 단 비스킷 리프어택(버프 해제)으로는 불가(피해 면역).
        //   EnemyBuffTurns와 동일하게 이 적이 행동(기본공격)할 때마다 1턴 차감(per-action 모델) — 글로벌 sim-turn 감소가 아님.
        public int ImmunityTurns { get; set; }

        // 스탯 (공성전 적은 장비/버프 없이 Enemy.Stats 그대로)
        public double FinalAtk { get; set; }
        public double FinalDef { get; set; }
        public double FinalSpd { get; set; }

        // 스킬 쿨다운 (초 기반, 행동 소요시간만큼 감소)
        public Dictionary<SkillType, double> SkillCooldowns { get; set; } = new();

        // 통합 효과 관리자 (적에게 걸린 디버프/상태이상)
        public EffectManager Effects { get; set; } = new();

        // 적에게 걸린 DoT (아군이 부여한 화상/출혈 등 지속 피해). 매 턴 틱.
        public List<SiegeDot> ActiveDots { get; set; } = new();

        // 이 적의 누적 피해(아군이 이 적에게 넣은 데미지) — 라운드/타겟 분석용
        public double TotalDamageTaken { get; set; }

        /// <summary>스킬 사용 가능 여부 (쿨다운 충족).</summary>
        public bool IsSkillReady(SkillType skillType)
            => !SkillCooldowns.TryGetValue(skillType, out var cd) || cd <= 0;
    }

    /// <summary>적에게 걸린 DoT 한 항목. 틱당 데미지는 등록 시점에 시전자 공격력·감쇄를 반영해 계산해 둔다.</summary>
    public class SiegeDot
    {
        public StatusEffectType Type { get; set; }
        public double TickDamage { get; set; }    // 매 턴 가하는 피해 (등록 시 계산: 시전자 atk × 배율 × 감쇄)
        public int RemainingTurns { get; set; }
        public string SourceName { get; set; }    // 시전 아군 (캐릭별 기여 집계용)
        public double Probability { get; set; } = 1.0;   // 부여 확률(기댓값 모델) — TickDamage에 이미 곱해짐. 조건 판정용
    }
}
