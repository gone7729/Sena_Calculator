using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using GameDamageCalculator.Models;
using GameDamageCalculator.Database;

namespace GameDamageCalculator.Services
{
    /// <summary>
    /// 스탯 계산 입력 데이터
    /// </summary>
    public class StatCalculationInput
    {
        // 캐릭터
        public Character Character { get; set; }
        public int TranscendLevel { get; set; }
        public bool IsSkillEnhanced { get; set; }
        public bool IsPassiveConditionMet { get; set; }
        public bool IsAwakened { get; set; }   // 각성 단계 패시브(자버프) 사용

        // 장비
        public IEnumerable<Equipment> Equipments { get; set; }

        // 활성 세트 전체 (2+2세트면 2개). 이게 지정되면 EquipSetName/Count 대신 이걸 쓴다.
        //   단일 세트만 받던 옛 필드는 2+2에서 한쪽(작은/뒤쪽) 세트 보너스를 통째로 누락시켰다.
        public List<EquipmentSet> EquipSets { get; set; }

        // [레거시] 단일 세트. EquipSets 미지정 시에만 사용.
        public string EquipSetName { get; set; }
        public int EquipSetCount { get; set; } = 4;

        // 잠재능력
        public int PotentialAtkLevel { get; set; }
        public int PotentialDefLevel { get; set; }
        public int PotentialHpLevel { get; set; }

        // 장신구
        public Accessory Accessory { get; set; }

        // 전용무기 (공격력 flat 247 + 조율 4슬롯). null이면 미적용.
        public ExclusiveWeapon ExclusiveWeapon { get; set; }

        // 진형
        public Formation Formation { get; set; }

        // 펫
        public Pet Pet { get; set; }
        public int PetStar { get; set; }
        public double PetOptionAtkRate { get; set; }
        public double PetOptionDefRate { get; set; }
        public double PetOptionHpRate { get; set; }

        // 버프/디버프
        public BuffSet TotalBuffs { get; set; }
        public DebuffSet TotalDebuffs { get; set; }

        // 분리된 파티버프 (지속/턴제/펫)
        public BuffSet PartyPermanentBuffs { get; set; }
        public BuffSet PartyTimedBuffs { get; set; }
        public BuffSet PartyPetBuffs { get; set; }
    }

    /// <summary>
    /// 스탯 계산 결과
    /// </summary>
    public class StatCalculationResult
    {
        // 기본 스탯 (버프 전)
        public double BaseAtk { get; set; }
        public double BaseDef { get; set; }
        public double BaseHp { get; set; }

        // 최종 스탯 (버프 후)
        public double FinalAtk { get; set; }
        public double FinalDef { get; set; }
        public double FinalHp { get; set; }
        public double FinalSpd { get; set; }

        // 기타 스탯
        public BaseStatSet DisplayStats { get; set; } = new BaseStatSet();

        // 스탯창 "받는 피해 감소" 중 버프가 아닌 부분(영웅 기본 + 초월 + 세트 + 장비 메인옵 + 스탯 비례 패시브).
        //   DisplayStats.Dmg_Rdc에는 전투 시작 시점의 파티·패시브 버프도 섞여 있어, 전투 중 Effects 버프와 합치면 이중 계산된다.
        public double StatDmgRdc { get; set; }

        // 3단계 공격력 버프 합(%) = 상시 + 턴제 + 펫. FinalAtk = (버프 前 공격력) × (1 + 이 값/100).
        //   공격력 감소 디버프가 이 합에서 빼는 방식이라(공성 영상 확인) 전투 중 재계산용으로 보관.
        public double Stage3AtkRate { get; set; }

        // 디버프 (UI 표시용)
        public DebuffSet CurrentDebuffs { get; set; }

        // 디버깅용 로그
        public StringBuilder DebugLog { get; set; } = new();
    }

    /// <summary>
    /// 스탯 계산 서비스
    /// </summary>
    public class StatCalculator
    {
        /// <summary>
        /// 전체 스탯 계산
        /// </summary>
        public StatCalculationResult Calculate(StatCalculationInput input)
        {
            var result = new StatCalculationResult();
            result.CurrentDebuffs = input.TotalDebuffs ?? new DebuffSet();

            // 캐릭터 공격 타입 (Physical/Magic) — 버프에서 Atk_Rate ↔ MagicAtk_Rate 선택에 사용
            AttackType atkType = input.Character?.AttackType ?? AttackType.Physical;

            // ========== 캐릭터 기본 스탯 ==========
            BaseStatSet characterStats = input.Character?.GetBaseStats() ?? new BaseStatSet();
            double baseAtk = characterStats.Atk;
            double baseDef = characterStats.Def;
            double baseHp = characterStats.Hp;

            // ========== 캐릭터 패시브 자버프 (지속/턴제 분리) ==========
            var (selfPermanentBuff, selfTimedBuff) = GetCharacterPassiveBuffSeparated(input);

            // ========== 파티버프 (지속/턴제/펫 분리) ==========
            BuffSet partyPermanentBuff = input.PartyPermanentBuffs ?? new BuffSet();
            BuffSet partyTimedBuff = input.PartyTimedBuffs ?? new BuffSet();
            BuffSet partyPetBuff = input.PartyPetBuffs ?? new BuffSet();

            // 패시브 자버프의 "실효 기여분" — 아래 스탯 합산에서 totalBuffs(파티 버프)에 더해진다.
            //   게임 룰: 상시 묶음(자기 패시브 + 다른 파티원 상시 버프) 안에서 같은 종류는 MaxMerge, 턴제 묶음도 동일.
            //   그래서 자기 몫 = max(자기, 파티) − 파티 (같은 묶음의 파티 값이 이미 totalBuffs에 들어 있으므로).
            //   예(2026-11 수요일 녹화): 나타 자기 3인기 33 + 라이언 파티 3인기 31 → 인게임 33 (합산 64 아님).
            //   공%·방%·체%는 아래에서 이미 Math.Max(파티, 자기)로 따로 처리 — 여기 값은 쓰지 않는다.
            BuffSet characterPassiveBuff = new BuffSet();
            characterPassiveBuff.Add(SelfShareAfterMaxMerge(selfPermanentBuff, partyPermanentBuff));
            characterPassiveBuff.Add(SelfShareAfterMaxMerge(selfTimedBuff, partyTimedBuff));

            // ========== 각종 스탯 소스 ==========
            var potentialStats = GetPotentialStats(input);
            var equipmentStats = GetEquipmentStats(input.Equipments);
            var accessoryStats = input.Accessory?.GetTotalStats() ?? new BaseStatSet();
            var transcendStats = input.Character?.GetTranscendStats(input.TranscendLevel) ?? new BaseStatSet();
            var setBonus = GetSetBonus(input);
            var petBaseStats = input.Pet?.GetBaseStats(input.PetStar) ?? new BaseStatSet();

            // 전용무기 (공격력 flat + 조율 4슬롯). null이면 빈 set — 영향 없음.
            var exclusiveStats = new BaseStatSet();
            input.ExclusiveWeapon?.ApplyTo(exclusiveStats);

            // ========== 버프 ==========
            BuffSet totalBuffs = input.TotalBuffs ?? new BuffSet();

            // ========== 디버그 로그: 피증 출처별 상세 ==========
            result.DebugLog.AppendLine("══════════ 스탯 출처별 상세 ══════════");
            result.DebugLog.AppendLine($"캐릭터: {input.Character?.Name}, 초월: {input.TranscendLevel}, 스강: {input.IsSkillEnhanced}");
            result.DebugLog.AppendLine($"세트: {DescribeSets(input)}");
            
            result.DebugLog.AppendLine("\n[피증% 출처]");
            result.DebugLog.AppendLine($"  캐릭터 기본: {characterStats.Dmg_Dealt}%");
            result.DebugLog.AppendLine($"  초월: {transcendStats.Dmg_Dealt}%");
            result.DebugLog.AppendLine($"  세트: {setBonus.Dmg_Dealt}%");
            result.DebugLog.AppendLine($"  장신구: {accessoryStats.Dmg_Dealt}%");
            result.DebugLog.AppendLine($"  버프: {totalBuffs.Dmg_Dealt}%");
            result.DebugLog.AppendLine($"  패시브 자버프: {characterPassiveBuff.Dmg_Dealt}%");
            double totalDmgDealt = characterStats.Dmg_Dealt + transcendStats.Dmg_Dealt + setBonus.Dmg_Dealt 
                + accessoryStats.Dmg_Dealt + totalBuffs.Dmg_Dealt + characterPassiveBuff.Dmg_Dealt;
            result.DebugLog.AppendLine($"  ★ 합계: {totalDmgDealt}%");

            result.DebugLog.AppendLine("\n[보피증% 출처]");
            result.DebugLog.AppendLine($"  캐릭터 기본: {characterStats.Dmg_Dealt_Bos}%");
            result.DebugLog.AppendLine($"  초월: {transcendStats.Dmg_Dealt_Bos}%");
            result.DebugLog.AppendLine($"  세트: {setBonus.Dmg_Dealt_Bos}%");
            result.DebugLog.AppendLine($"  장신구: {accessoryStats.Dmg_Dealt_Bos}%");
            result.DebugLog.AppendLine($"  버프: {totalBuffs.Dmg_Dealt_Bos}%");
            result.DebugLog.AppendLine($"  패시브 자버프: {characterPassiveBuff.Dmg_Dealt_Bos}%");
            double totalDmgDealtBos = characterStats.Dmg_Dealt_Bos + transcendStats.Dmg_Dealt_Bos 
                + setBonus.Dmg_Dealt_Bos + accessoryStats.Dmg_Dealt_Bos 
                + totalBuffs.Dmg_Dealt_Bos + characterPassiveBuff.Dmg_Dealt_Bos;
            result.DebugLog.AppendLine($"  ★ 합계: {totalDmgDealtBos}%");

            result.DebugLog.AppendLine("\n[타입피증% 출처]");
            result.DebugLog.AppendLine($"  캐릭터 기본: {characterStats.Dmg_Dealt_Type}%");
            result.DebugLog.AppendLine($"  초월: {transcendStats.Dmg_Dealt_Type}%");
            result.DebugLog.AppendLine($"  세트: {setBonus.Dmg_Dealt_Type}%");
            result.DebugLog.AppendLine($"  장신구: {accessoryStats.Dmg_Dealt_Type}%");
            result.DebugLog.AppendLine($"  버프: {totalBuffs.Dmg_Dealt_Type}%");
            result.DebugLog.AppendLine($"  패시브 자버프: {characterPassiveBuff.Dmg_Dealt_Type}%");
            if (totalBuffs.Mark_Energeia > 0 || characterPassiveBuff.Mark_Energeia > 0)
                result.DebugLog.AppendLine($"  표식(에네르게이아): 버프{totalBuffs.Mark_Energeia}% + 패시브{characterPassiveBuff.Mark_Energeia}%");
            if (totalBuffs.Mark_Purify > 0 || characterPassiveBuff.Mark_Purify > 0)
                result.DebugLog.AppendLine($"  마력 정화: 버프{totalBuffs.Mark_Purify}% + 패시브{characterPassiveBuff.Mark_Purify}%");
            double totalDmgDealtType = characterStats.Dmg_Dealt_Type + transcendStats.Dmg_Dealt_Type
                + setBonus.Dmg_Dealt_Type + accessoryStats.Dmg_Dealt_Type
                + totalBuffs.Dmg_Dealt_Type + characterPassiveBuff.Dmg_Dealt_Type
                + totalBuffs.TypedDmgDealt(atkType) + characterPassiveBuff.TypedDmgDealt(atkType)   // 물리/마법 한정 피해량 — 자기 공격 타입 것만
                + totalBuffs.Mark_Energeia + characterPassiveBuff.Mark_Energeia
                + totalBuffs.Mark_Purify + characterPassiveBuff.Mark_Purify;
            result.DebugLog.AppendLine($"  ★ 합계: {totalDmgDealtType}%");

            result.DebugLog.AppendLine("\n[1-3인기% 출처]");
            result.DebugLog.AppendLine($"  캐릭터 기본: {characterStats.Dmg_Dealt_1to3}%");
            result.DebugLog.AppendLine($"  초월: {transcendStats.Dmg_Dealt_1to3}%");
            result.DebugLog.AppendLine($"  세트: {setBonus.Dmg_Dealt_1to3}%");
            result.DebugLog.AppendLine($"  장신구: {accessoryStats.Dmg_Dealt_1to3}%");
            result.DebugLog.AppendLine($"  버프: {totalBuffs.Dmg_Dealt_1to3}%");
            result.DebugLog.AppendLine($"  패시브 자버프: {characterPassiveBuff.Dmg_Dealt_1to3}%");
            double totalDmg1to3 = characterStats.Dmg_Dealt_1to3 + transcendStats.Dmg_Dealt_1to3 
                + setBonus.Dmg_Dealt_1to3 + accessoryStats.Dmg_Dealt_1to3 
                + totalBuffs.Dmg_Dealt_1to3 + characterPassiveBuff.Dmg_Dealt_1to3;
            result.DebugLog.AppendLine($"  ★ 합계: {totalDmg1to3}%");

            result.DebugLog.AppendLine("\n[4-5인기% 출처]");
            result.DebugLog.AppendLine($"  캐릭터 기본: {characterStats.Dmg_Dealt_4to5}%");
            result.DebugLog.AppendLine($"  초월: {transcendStats.Dmg_Dealt_4to5}%");
            result.DebugLog.AppendLine($"  세트: {setBonus.Dmg_Dealt_4to5}%");
            result.DebugLog.AppendLine($"  장신구: {accessoryStats.Dmg_Dealt_4to5}%");
            result.DebugLog.AppendLine($"  버프: {totalBuffs.Dmg_Dealt_4to5}%");
            result.DebugLog.AppendLine($"  패시브 자버프: {characterPassiveBuff.Dmg_Dealt_4to5}%");
            double totalDmg4to5 = characterStats.Dmg_Dealt_4to5 + transcendStats.Dmg_Dealt_4to5 
                + setBonus.Dmg_Dealt_4to5 + accessoryStats.Dmg_Dealt_4to5 
                + totalBuffs.Dmg_Dealt_4to5 + characterPassiveBuff.Dmg_Dealt_4to5;
            result.DebugLog.AppendLine($"  ★ 합계: {totalDmg4to5}%");

            result.DebugLog.AppendLine("\n[방무% 출처]");
            result.DebugLog.AppendLine($"  캐릭터 기본: {characterStats.Arm_Pen}%");
            result.DebugLog.AppendLine($"  초월: {transcendStats.Arm_Pen}%");
            result.DebugLog.AppendLine($"  세트: {setBonus.Arm_Pen}%");
            result.DebugLog.AppendLine($"  버프: {totalBuffs.Arm_Pen}%");
            result.DebugLog.AppendLine($"  패시브 자버프: {characterPassiveBuff.Arm_Pen}%");
            double totalArmPen = characterStats.Arm_Pen + transcendStats.Arm_Pen + setBonus.Arm_Pen 
                + totalBuffs.Arm_Pen + characterPassiveBuff.Arm_Pen;
            result.DebugLog.AppendLine($"  ★ 합계: {totalArmPen}%");

            result.DebugLog.AppendLine("\n[치피% 출처]");
            result.DebugLog.AppendLine($"  캐릭터 기본: {characterStats.Cri_Dmg}%");
            result.DebugLog.AppendLine($"  초월: {transcendStats.Cri_Dmg}%");
            result.DebugLog.AppendLine($"  세트: {setBonus.Cri_Dmg}%");
            result.DebugLog.AppendLine($"  장비 메인: {equipmentStats.MainStats.Cri_Dmg}%");
            result.DebugLog.AppendLine($"  장비 부옵: {equipmentStats.SubStats.Cri_Dmg}%");
            result.DebugLog.AppendLine($"  장신구: {accessoryStats.Cri_Dmg}%");
            result.DebugLog.AppendLine($"  버프: {totalBuffs.Cri_Dmg}%");
            result.DebugLog.AppendLine($"  패시브 자버프: {characterPassiveBuff.Cri_Dmg}%");
            double totalCriDmg = characterStats.Cri_Dmg + transcendStats.Cri_Dmg + setBonus.Cri_Dmg 
                + equipmentStats.SubStats.Cri_Dmg + equipmentStats.MainStats.Cri_Dmg 
                + accessoryStats.Cri_Dmg + totalBuffs.Cri_Dmg + characterPassiveBuff.Cri_Dmg;
            result.DebugLog.AppendLine($"  ★ 합계: {totalCriDmg}%");

            result.DebugLog.AppendLine("\n[약피% 출처]");
            result.DebugLog.AppendLine($"  캐릭터 기본: {characterStats.Wek_Dmg}%");
            result.DebugLog.AppendLine($"  초월: {transcendStats.Wek_Dmg}%");
            result.DebugLog.AppendLine($"  세트: {setBonus.Wek_Dmg}%");
            result.DebugLog.AppendLine($"  버프: {totalBuffs.Wek_Dmg}%");
            result.DebugLog.AppendLine($"  패시브 자버프: {characterPassiveBuff.Wek_Dmg}%");
            double totalWekDmg = characterStats.Wek_Dmg + transcendStats.Wek_Dmg + setBonus.Wek_Dmg 
                + totalBuffs.Wek_Dmg + characterPassiveBuff.Wek_Dmg;
            result.DebugLog.AppendLine($"  ★ 합계: {totalWekDmg}%");

            // ========== 깡스탯 합계 ==========
            double equipFlatAtk = EquipmentDb.EquipStatTable.CommonWeaponStat.Atk * 2;
            double equipFlatDef = EquipmentDb.EquipStatTable.CommonArmorStat.Def * 2;
            // 방어구 2부위 모두 방어력+생명력 기본치 보유 (2026-10 연습전투 스탯창 실측: 나타 생명력 7,943 = 1079×2 반영값)
            double equipFlatHp = EquipmentDb.EquipStatTable.CommonArmorStat.Hp * 2;

            // 패시브 FlatBonus (예: 밀리아 「광채의 수정비늘」 Def +1009, Hp +3929)
            var passiveLevelData = input.Character?.Passive?.GetLevelData(input.IsSkillEnhanced);
            var passiveFlatBonus = passiveLevelData?.FlatBonus ?? new BaseStatSet();

            // 전용무기 flat: 캐릭터 AttackType에 맞춰 Atk 또는 MagicAtk 한쪽만 채워져 있다.
            // exclusiveStats.Atk (물리 무기) 또는 exclusiveStats.MagicAtk (마법 무기) 중 active한 값을 사용.
            double exclusiveFlatAtk = atkType == AttackType.Magic ? exclusiveStats.MagicAtk : exclusiveStats.Atk;

            double flatAtk = equipFlatAtk + potentialStats.Atk + equipmentStats.SubStats.Atk
                           + petBaseStats.Atk + equipmentStats.MainStats.Atk + passiveFlatBonus.Atk
                           + exclusiveFlatAtk;
            double flatDef = equipFlatDef + potentialStats.Def + equipmentStats.SubStats.Def
                           + petBaseStats.Def + equipmentStats.MainStats.Def + passiveFlatBonus.Def
                           + exclusiveStats.Def;
            double flatHp = equipFlatHp + potentialStats.Hp + equipmentStats.SubStats.Hp
                          + petBaseStats.Hp + equipmentStats.MainStats.Hp + passiveFlatBonus.Hp
                          + exclusiveStats.Hp;   // 전용장비 생명력 flat (예: 비스킷 883)

            // ========== 속공 계산 ==========
            double totalSpd = characterStats.Spd + equipmentStats.SubStats.Spd;

            // ========== 합연산% (스탯창에 포함되는 것들) ==========
            double formationAtkRate = input.Formation?.GetAtkRate() ?? 0;
            double formationDefRate = input.Formation?.GetDefRate() ?? 0;

            // 스탯창 공격력%: 진형, 펫잠재 제외 (이것들은 기초공에만 적용)
            // 전용무기 조율(Atk_Rate/Def_Rate/Hp_Rate)도 합산.
            double totalAtkRate = transcendStats.Atk_Rate
                + setBonus.Atk_Rate + equipmentStats.SubStats.Atk_Rate
                + accessoryStats.Atk_Rate
                + equipmentStats.MainStats.Atk_Rate
                + exclusiveStats.Atk_Rate;

            double totalDefRate = transcendStats.Def_Rate
                + setBonus.Def_Rate + equipmentStats.SubStats.Def_Rate
                + accessoryStats.Def_Rate
                + equipmentStats.MainStats.Def_Rate
                + exclusiveStats.Def_Rate;

            double totalHpRate = transcendStats.Hp_Rate
                + setBonus.Hp_Rate + equipmentStats.SubStats.Hp_Rate
                + accessoryStats.Hp_Rate + input.PetOptionHpRate
                + equipmentStats.MainStats.Hp_Rate
                + exclusiveStats.Hp_Rate;

            // ========== 버프% (지속끼리 Max, 턴제+펫 합연산) ==========
            result.DebugLog.AppendLine("\n[버프% 중복 처리 - 지속/턴제+펫 분리]");

            // 공격력% — 캐릭터 AttackType에 따라 Atk_Rate 또는 MagicAtk_Rate 선택
            string atkLabel = atkType == AttackType.Magic ? "마공%" : "공%";
            result.DebugLog.AppendLine($"  [{atkLabel}] 파티지속: {EffAtkRate(partyPermanentBuff, atkType)}%, 자버프지속: {EffAtkRate(selfPermanentBuff, atkType)}%");
            result.DebugLog.AppendLine($"  [{atkLabel}] 파티턴제: {EffAtkRate(partyTimedBuff, atkType)}%, 자버프턴제: {EffAtkRate(selfTimedBuff, atkType)}%");
            result.DebugLog.AppendLine($"  [{atkLabel}] 펫스킬: {EffAtkRate(partyPetBuff, atkType)}%");
            double permanentAtkRate = Math.Max(EffAtkRate(partyPermanentBuff, atkType), EffAtkRate(selfPermanentBuff, atkType));
            double timedAtkRate = Math.Max(EffAtkRate(partyTimedBuff, atkType), EffAtkRate(selfTimedBuff, atkType));
            double petAtkRate = EffAtkRate(partyPetBuff, atkType);
            double totalBuffAtkRate = permanentAtkRate + timedAtkRate + petAtkRate;
            double atkMultiplier = 1 + totalBuffAtkRate / 100.0;
            result.DebugLog.AppendLine($"  ★ 지속: {permanentAtkRate}% + 턴제: {timedAtkRate}% + 펫: {petAtkRate}% = {totalBuffAtkRate}% → {atkMultiplier:F4}x");

            // 방어력%
            result.DebugLog.AppendLine($"  [방%] 파티지속: {partyPermanentBuff.Def_Rate}%, 자버프지속: {selfPermanentBuff.Def_Rate}%");
            result.DebugLog.AppendLine($"  [방%] 파티턴제: {partyTimedBuff.Def_Rate}%, 자버프턴제: {selfTimedBuff.Def_Rate}%");
            result.DebugLog.AppendLine($"  [방%] 펫스킬: {partyPetBuff.Def_Rate}%");
            double permanentDefRate = Math.Max(partyPermanentBuff.Def_Rate, selfPermanentBuff.Def_Rate);
            double timedDefRate = Math.Max(partyTimedBuff.Def_Rate, selfTimedBuff.Def_Rate);
            double petDefRate = partyPetBuff.Def_Rate;
            double totalBuffDefRate = permanentDefRate + timedDefRate + petDefRate;
            double defMultiplier = 1 + totalBuffDefRate / 100.0;
            result.DebugLog.AppendLine($"  ★ 지속: {permanentDefRate}% + 턴제: {timedDefRate}% + 펫: {petDefRate}% = {totalBuffDefRate}% → {defMultiplier:F4}x");

            // 체력%
            result.DebugLog.AppendLine($"  [체%] 파티지속: {partyPermanentBuff.Hp_Rate}%, 자버프지속: {selfPermanentBuff.Hp_Rate}%");
            result.DebugLog.AppendLine($"  [체%] 파티턴제: {partyTimedBuff.Hp_Rate}%, 자버프턴제: {selfTimedBuff.Hp_Rate}%");
            result.DebugLog.AppendLine($"  [체%] 펫스킬: {partyPetBuff.Hp_Rate}%");
            double permanentHpRate = Math.Max(partyPermanentBuff.Hp_Rate, selfPermanentBuff.Hp_Rate);
            double timedHpRate = Math.Max(partyTimedBuff.Hp_Rate, selfTimedBuff.Hp_Rate);
            double petHpRate = partyPetBuff.Hp_Rate;
            double totalBuffHpRate = permanentHpRate + timedHpRate + petHpRate;
            double hpMultiplier = 1 + totalBuffHpRate / 100.0;
            result.DebugLog.AppendLine($"  ★ 지속: {permanentHpRate}% + 턴제: {timedHpRate}% + 펫: {petHpRate}% = {totalBuffHpRate}% → {hpMultiplier:F4}x");

            // ========== 기본 스탯 (스탯창 = 진형/펫잠재 제외) ==========
            double baseStatAtk = baseAtk * (1 + totalAtkRate / 100.0) + flatAtk;
            double baseStatDef = baseDef * (1 + totalDefRate / 100.0) + flatDef;
            double baseStatHp  = baseHp * (1 + totalHpRate / 100.0) + flatHp;

            // ========== 별도 보너스 (기초공에만 적용: 진형 + 펫잠재공%) ==========
            double separateBonusAtk = baseAtk * (formationAtkRate + input.PetOptionAtkRate) / 100.0;
            double separateBonusDef = baseDef * (formationDefRate + input.PetOptionDefRate) / 100.0;
            result.DebugLog.AppendLine($"\n[별도 보너스 (기초공에만 적용)]");
            result.DebugLog.AppendLine($"  진형공%: {formationAtkRate}%, 펫잠재공%: {input.PetOptionAtkRate}%");
            result.DebugLog.AppendLine($"  → 기초공{baseAtk} × ({formationAtkRate} + {input.PetOptionAtkRate})% = {separateBonusAtk:F0}");

            // ========== 스탯 비례 증가 ==========
            var scalingBonus = CalculateStatScaling(input, baseStatAtk + separateBonusAtk, baseStatDef + separateBonusDef, baseStatHp, totalSpd);
            baseStatAtk += scalingBonus.Atk;
            baseStatDef += scalingBonus.Def;
            baseStatHp += scalingBonus.Hp;

            // ========== 버프 전 최종 (스탯창 + 별도보너스) ==========
            double preBuffAtk = baseStatAtk + separateBonusAtk;
            double preBuffDef = baseStatDef + separateBonusDef;

            // ========== 최종 스탯 (버프 적용 후 - 곱연산) ==========
            // 공식: 최종공격력 = (스탯공격력 + 펫깡공 + 기초공 * (진형 + 펫잠재%)) * (1+지속%) * (1+턴제%) * (1+펫%)
            result.FinalAtk = preBuffAtk * atkMultiplier;
            result.Stage3AtkRate = totalBuffAtkRate;
            result.FinalDef = preBuffDef * defMultiplier;
            result.FinalHp  = baseStatHp * hpMultiplier;
            result.FinalSpd = totalSpd;

            // ========== 순수 기본 스탯 ==========
            double flatAtkBase = equipFlatAtk + potentialStats.Atk + equipmentStats.SubStats.Atk + equipmentStats.MainStats.Atk;
            double flatDefBase = equipFlatDef + potentialStats.Def + equipmentStats.SubStats.Def + equipmentStats.MainStats.Def;
            double flatHpBase  = equipFlatHp  + potentialStats.Hp  + equipmentStats.SubStats.Hp  + equipmentStats.MainStats.Hp;
            result.BaseAtk = baseAtk * (1 + (equipmentStats.MainStats.Atk_Rate + equipmentStats.SubStats.Atk_Rate 
                + transcendStats.Atk_Rate + accessoryStats.Atk_Rate + setBonus.Atk_Rate) / 100) + flatAtkBase;
            result.BaseDef = baseDef * (1 + (equipmentStats.MainStats.Def_Rate + equipmentStats.SubStats.Def_Rate 
                + transcendStats.Def_Rate + accessoryStats.Def_Rate + setBonus.Def_Rate) / 100) + flatDefBase;
            result.BaseHp  = baseHp  * (1 + (equipmentStats.MainStats.Hp_Rate + equipmentStats.SubStats.Hp_Rate 
                + transcendStats.Hp_Rate  + accessoryStats.Hp_Rate  + setBonus.Hp_Rate) / 100)  + flatHpBase;

            // ========== 기타 스탯 ==========
            result.DisplayStats = CalculateDisplayStats(
                characterStats, transcendStats, setBonus,
                equipmentStats, accessoryStats, exclusiveStats,
                totalBuffs, characterPassiveBuff,
                totalAtkRate, scalingBonus.Cri, scalingBonus.DmgRdc,
                permanentAtkRate, timedAtkRate, petAtkRate
            );
            // 물리/마법 한정 피해량 버프(Dmg_Dealt_Phys/Mag)는 자기 공격 타입 것만 타입피증에 합산.
            //   2026-12-02 유저 지적: 관우 「만인지적」 물리 피해량 증가가 마법형(나타·미호·쥬리)에게 적용되던 버그.
            result.DisplayStats.Dmg_Dealt_Type += totalBuffs.TypedDmgDealt(atkType) + characterPassiveBuff.TypedDmgDealt(atkType);
            result.DisplayStats.Eff_Acc += passiveFlatBonus.Eff_Acc;   // 패시브 효과 적용 확률 (파이 「영원한 불꽃」 +26)
            result.StatDmgRdc = characterStats.Dmg_Rdc + transcendStats.Dmg_Rdc + setBonus.Dmg_Rdc
                + equipmentStats.MainStats.Dmg_Rdc + scalingBonus.DmgRdc;

            // 디버그 출력 (파일)
            System.Diagnostics.Debug.WriteLine(result.DebugLog.ToString());
            try { System.IO.File.WriteAllText("stat_debug.txt", result.DebugLog.ToString(), Encoding.UTF8); } catch { }

            return result;
        }

        #region Private Helper Methods

        /// <summary>
        /// 캐릭터 AttackType에 맞는 effective 공격력% 추출.
        /// Magic 캐릭터는 MagicAtk_Rate를, Physical은 Atk_Rate를 사용.
        /// </summary>
        private static double EffAtkRate(BuffSet buff, AttackType type)
        {
            if (buff == null) return 0;
            return type == AttackType.Magic ? buff.MagicAtk_Rate : buff.Atk_Rate;
        }

        /// <summary>
        /// 같은 묶음 안 MaxMerge 시 자기 패시브가 파티 값 위에 추가로 얹는 몫 = max(자기, 파티) − 파티 (필드별).
        /// 둘 중 하나라도 0 이하이면(한쪽만 있거나 감소값) 자기 값을 그대로 쓴다.
        /// </summary>
        private static BuffSet SelfShareAfterMaxMerge(BuffSet self, BuffSet party)
        {
            var r = new BuffSet();
            foreach (var p in typeof(BuffSet).GetProperties())
            {
                if (p.PropertyType != typeof(double) || !p.CanWrite) continue;
                double s = (double)p.GetValue(self), q = (double)p.GetValue(party);
                p.SetValue(r, (s > 0 && q > 0) ? Math.Max(s, q) - q : s);
            }
            return r;
        }

        /// <summary>
        /// 캐릭터 패시브 자버프를 지속/턴제 분리하여 반환
        /// </summary>
        private (BuffSet Permanent, BuffSet Timed) GetCharacterPassiveBuffSeparated(StatCalculationInput input)
        {
            BuffSet permanent = new BuffSet();
            BuffSet timed = new BuffSet();

            if (input.Character?.Passive == null) return (permanent, timed);

            // 상시 자버프 (지속)
            var permanentBuff = input.Character.Passive.GetTotalSelfBuff(
                input.IsSkillEnhanced, input.TranscendLevel, input.IsAwakened);
            if (permanentBuff != null) permanent.Add(permanentBuff);

            // 턴제 자버프 (조건 충족 시)
            if (input.IsPassiveConditionMet)
            {
                var timedBuff = input.Character.Passive.GetConditionalSelfBuff(
                    input.IsSkillEnhanced, input.TranscendLevel, input.IsAwakened, input.Formation?.IsBackPosition);
                if (timedBuff != null) timed.Add(timedBuff);
            }

            return (permanent, timed);
        }

        private BaseStatSet GetPotentialStats(StatCalculationInput input)
        {
            BaseStatSet stats = new BaseStatSet();

            string grade = input.Character?.Grade ?? "전설";
            var potentialStats = StatTable.PotentialDb.GetStats(grade);

            if (input.PotentialAtkLevel > 0)
                stats.Atk = potentialStats["공격력"][input.PotentialAtkLevel - 1];
            if (input.PotentialDefLevel > 0)
                stats.Def = potentialStats["방어력"][input.PotentialDefLevel - 1];
            if (input.PotentialHpLevel > 0)
                stats.Hp = potentialStats["생명력"][input.PotentialHpLevel - 1];

            return stats;
        }

        private (BaseStatSet MainStats, BaseStatSet SubStats) GetEquipmentStats(IEnumerable<Equipment> equipments)
        {
            BaseStatSet mainStats = new BaseStatSet();
            BaseStatSet subStats = new BaseStatSet();

            if (equipments == null) return (mainStats, subStats);

            foreach (var equip in equipments)
            {
                mainStats.Add(equip.GetMainStats());
                subStats.Add(equip.GetSubStats());
            }

            return (mainStats, subStats);
        }

        /// <summary>
        /// 활성 세트 전부의 보너스 합. 2+2세트면 두 세트의 2세트 효과가 모두 붙는다.
        /// EquipSets가 지정되면 그것을, 아니면 레거시 단일 세트(EquipSetName/Count)를 쓴다.
        /// </summary>
        /// <summary>장비 4부위만으로 맞춘 치명·약점 수치: 영웅 기본 + 초월 + 세트 + 장비 메인옵·부옵.
        ///   장신구·전용장비·패시브·버프는 뺀다 — 리포트에서 "장비로 얼마를 챙겼나"를 보여 주는 용도.</summary>
        public BaseStatSet GearOnlyCritWeak(Character character, int transcendLevel, EquipmentLoadout loadout)
        {
            var c = character?.GetBaseStats() ?? new BaseStatSet();
            var t = character?.GetTranscendStats(transcendLevel) ?? new BaseStatSet();
            var e = GetEquipmentStats(loadout?.GetEquipments());
            var st = new BaseStatSet();
            foreach (var set in loadout?.GetActiveSets() ?? new List<EquipmentSet>())
                st.Add(GetSetBonus(set?.SetName, set?.PieceCount ?? 0));
            return new BaseStatSet
            {
                Cri = c.Cri + t.Cri + st.Cri + e.MainStats.Cri + e.SubStats.Cri,
                Cri_Dmg = c.Cri_Dmg + t.Cri_Dmg + st.Cri_Dmg + e.MainStats.Cri_Dmg + e.SubStats.Cri_Dmg,
                Wek = c.Wek + t.Wek + st.Wek + e.MainStats.Wek + e.SubStats.Wek,
                Wek_Dmg = c.Wek_Dmg + t.Wek_Dmg + st.Wek_Dmg,
            };
        }

        private BaseStatSet GetSetBonus(StatCalculationInput input)
        {
            BaseStatSet total = new BaseStatSet();

            if (input.EquipSets != null && input.EquipSets.Count > 0)
            {
                foreach (var set in input.EquipSets)
                    total.Add(GetSetBonus(set?.SetName, set?.PieceCount ?? 0));
                return total;
            }

            total.Add(GetSetBonus(input.EquipSetName, input.EquipSetCount));
            return total;
        }

        private BaseStatSet GetSetBonus(string setName, int setCount)
        {
            BaseStatSet total = new BaseStatSet();

            if (string.IsNullOrEmpty(setName) || setName == "없음")
                return total;

            if (EquipmentDb.SetEffects.TryGetValue(setName, out var setData))
            {
                // 4세트면 4세트만, 2세트면 2세트만 적용 (중복 X — DB의 4세트 값이 2세트를 대체하는 총량)
                if (setCount >= 4 && setData.TryGetValue(4, out var bonus4))
                {
                    total.Add(bonus4);
                }
                else if (setCount >= 2 && setData.TryGetValue(2, out var bonus2))
                {
                    total.Add(bonus2);
                }
            }

            return total;
        }

        private static string DescribeSets(StatCalculationInput input)
        {
            if (input.EquipSets != null && input.EquipSets.Count > 0)
                return string.Join(" + ", input.EquipSets.Select(s => $"{s.SetName} {s.PieceCount}세트"));
            return $"{input.EquipSetName} {input.EquipSetCount}세트";
        }

        private (double Atk, double Def, double Hp, double Cri, double Blk, double DmgRdc) CalculateStatScaling(
            StatCalculationInput input, double baseAtk, double baseDef, double baseHp, double spd)
        {
            double scalingAtk = 0, scalingDef = 0, scalingHp = 0, scalingCri = 0, scalingBlk = 0, scalingDmgRdc = 0;

            if (input.Character?.Passive == null) return (0, 0, 0, 0, 0, 0);

            var passiveData = input.Character.Passive.GetLevelData(input.IsSkillEnhanced);
            if (passiveData?.StatScalings == null) return (0, 0, 0, 0, 0, 0);

            foreach (var scaling in passiveData.StatScalings)
            {
                double sourceValue = scaling.SourceStat switch
                {
                    StatType.Spd => spd,
                    StatType.Hp => baseHp,
                    StatType.Def => baseDef,
                    StatType.Atk => baseAtk,
                    StatType.Blk => scalingBlk,
                    StatType.Dmg_Rdc => scalingDmgRdc,
                    _ => 0
                };

                double bonus = CalcScalingBonus(sourceValue, scaling);

                switch (scaling.TargetStat)
                {
                    case StatType.Atk: scalingAtk += bonus; break;
                    case StatType.Def: scalingDef += bonus; break;
                    case StatType.Hp: scalingHp += bonus; break;
                    case StatType.Cri: scalingCri += bonus; break;
                    case StatType.Blk: scalingBlk += bonus; break;
                    case StatType.Dmg_Rdc: scalingDmgRdc += bonus; break;
                }
            }

            return (scalingAtk, scalingDef, scalingHp, scalingCri, scalingBlk, scalingDmgRdc);
        }

        private double CalcScalingBonus(double sourceValue, StatScaling scaling)
        {
            if (scaling == null || scaling.SourceUnit <= 0) return 0;
            double multiplier = Math.Floor(sourceValue / scaling.SourceUnit);
            double bonus = multiplier * scaling.PerUnit;
            return Math.Min(bonus, scaling.MaxValue);
        }

        private BaseStatSet CalculateDisplayStats(
            BaseStatSet characterStats, BaseStatSet transcendStats, BaseStatSet setBonus,
            (BaseStatSet MainStats, BaseStatSet SubStats) equipmentStats, BaseStatSet accessoryStats,
            BaseStatSet exclusiveStats,
            BuffSet totalBuffs, BuffSet characterPassiveBuff,
            double totalAtkRate, double scalingCri, double scalingDmgRdc,
            double buffPermanentAtkRate, double buffTimedAtkRate, double buffPetAtkRate)
        {
            return new BaseStatSet
            {
                Cri = characterStats.Cri + transcendStats.Cri + setBonus.Cri
                    + equipmentStats.SubStats.Cri + equipmentStats.MainStats.Cri
                    + accessoryStats.Cri + characterPassiveBuff.Cri + totalBuffs.Cri + scalingCri,

                Cri_Dmg = characterStats.Cri_Dmg + transcendStats.Cri_Dmg + setBonus.Cri_Dmg
                    + equipmentStats.SubStats.Cri_Dmg + equipmentStats.MainStats.Cri_Dmg
                    + accessoryStats.Cri_Dmg + totalBuffs.Cri_Dmg + characterPassiveBuff.Cri_Dmg,

                Wek = characterStats.Wek + transcendStats.Wek + setBonus.Wek
                    + equipmentStats.SubStats.Wek + equipmentStats.MainStats.Wek
                    + accessoryStats.Wek + totalBuffs.Wek + characterPassiveBuff.Wek,

                Wek_Dmg = characterStats.Wek_Dmg + transcendStats.Wek_Dmg + setBonus.Wek_Dmg
                    + totalBuffs.Wek_Dmg + characterPassiveBuff.Wek_Dmg,

                Dmg_Dealt = characterStats.Dmg_Dealt + transcendStats.Dmg_Dealt + setBonus.Dmg_Dealt
                    + accessoryStats.Dmg_Dealt + totalBuffs.Dmg_Dealt + characterPassiveBuff.Dmg_Dealt
                    + exclusiveStats.Dmg_Dealt,

                // 피해증폭(전용장비) — 피증과 별개 최종 곱 (DamageInput.DmgAmp)
                Dmg_Amp = exclusiveStats.Dmg_Amp,

                Dmg_Dealt_Bos = characterStats.Dmg_Dealt_Bos + transcendStats.Dmg_Dealt_Bos
                    + setBonus.Dmg_Dealt_Bos + accessoryStats.Dmg_Dealt_Bos
                    + totalBuffs.Dmg_Dealt_Bos + characterPassiveBuff.Dmg_Dealt_Bos,

                Dmg_Dealt_Type = characterStats.Dmg_Dealt_Type + transcendStats.Dmg_Dealt_Type
                    + setBonus.Dmg_Dealt_Type + accessoryStats.Dmg_Dealt_Type
                    + totalBuffs.Dmg_Dealt_Type + characterPassiveBuff.Dmg_Dealt_Type
                    + totalBuffs.Mark_Energeia + characterPassiveBuff.Mark_Energeia
                    + totalBuffs.Mark_Purify + characterPassiveBuff.Mark_Purify,

                Arm_Pen = characterStats.Arm_Pen + transcendStats.Arm_Pen + setBonus.Arm_Pen
                    + totalBuffs.Arm_Pen + characterPassiveBuff.Arm_Pen,

                Blk = characterStats.Blk + transcendStats.Blk + setBonus.Blk
                    + equipmentStats.SubStats.Blk + equipmentStats.MainStats.Blk + accessoryStats.Blk,
                // 막기 피해 감소율(수문장 4세트 10% 등) — 막기 성공 시 기본 50%에 더해지는 감소분 (아군 피격 계산용)
                Blk_Red = characterStats.Blk_Red + transcendStats.Blk_Red + setBonus.Blk_Red + accessoryStats.Blk_Red,

                Eff_Hit = characterStats.Eff_Hit + transcendStats.Eff_Hit + setBonus.Eff_Hit
                    + equipmentStats.SubStats.Eff_Hit + equipmentStats.MainStats.Eff_Hit
                    + accessoryStats.Eff_Hit + totalBuffs.Eff_Hit + characterPassiveBuff.Eff_Hit
                    + exclusiveStats.Eff_Hit,

                Eff_Res = characterStats.Eff_Res + transcendStats.Eff_Res + setBonus.Eff_Res
                    + equipmentStats.SubStats.Eff_Res + equipmentStats.MainStats.Eff_Res
                    + accessoryStats.Eff_Res + totalBuffs.Eff_Res + characterPassiveBuff.Eff_Res
                    + exclusiveStats.Eff_Res,

                Eff_Acc = characterStats.Eff_Acc + transcendStats.Eff_Acc + setBonus.Eff_Acc,

                Dmg_Rdc = characterStats.Dmg_Rdc + transcendStats.Dmg_Rdc + setBonus.Dmg_Rdc
                    + equipmentStats.MainStats.Dmg_Rdc + totalBuffs.Dmg_Rdc + characterPassiveBuff.Dmg_Rdc
                    + scalingDmgRdc,

                Dmg_Dealt_1to3 = characterStats.Dmg_Dealt_1to3 + transcendStats.Dmg_Dealt_1to3
                    + setBonus.Dmg_Dealt_1to3 + accessoryStats.Dmg_Dealt_1to3
                    + totalBuffs.Dmg_Dealt_1to3 + characterPassiveBuff.Dmg_Dealt_1to3,
                // 1인 공격기 전용 / 3인 공격기 전용 (1~3인기와 별개 — 대상 수가 정확히 1/3일 때만)
                Dmg_Dealt_1 = totalBuffs.Dmg_Dealt_1 + characterPassiveBuff.Dmg_Dealt_1,
                Dmg_Dealt_3 = totalBuffs.Dmg_Dealt_3 + characterPassiveBuff.Dmg_Dealt_3,

                Dmg_Dealt_4to5 = characterStats.Dmg_Dealt_4to5 + transcendStats.Dmg_Dealt_4to5
                    + setBonus.Dmg_Dealt_4to5 + accessoryStats.Dmg_Dealt_4to5
                    + totalBuffs.Dmg_Dealt_4to5 + characterPassiveBuff.Dmg_Dealt_4to5,

                // 전용무기 신규 스탯 — 파쇄(공격 시 대상 막기↓) / 탄성(받는 치명 피해↓)
                Block_Reduction = exclusiveStats.Block_Reduction,
                CritDmg_Taken_Reduction = exclusiveStats.CritDmg_Taken_Reduction,

                // 버프%: Max 처리된 지속+턴제+펫 값 사용
                Atk_Rate = totalAtkRate + buffPermanentAtkRate + buffTimedAtkRate + buffPetAtkRate
            };

        }

        #endregion
    }
}
