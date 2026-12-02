using System;

namespace GameDamageCalculator.Models
{
    /// <summary>
    /// 버프 (모든 스탯 보너스 통합)
    /// </summary>
    public class BuffSet
    {
        // ===== 기본 스탯 % =====
        public double Atk_Rate { get; set; }        // 공격력% (공격형 캐릭터 전용 버프)
        public double MagicAtk_Rate { get; set; }   // 마법 공격력% (마법형 캐릭터 전용 버프)
        public double Def_Rate { get; set; }        // 방어력%
        public double Hp_Rate { get; set; }         // 체력%

        // ===== 치명타 =====
        public double Cri { get; set; }             // 치명타 확률
        public double Cri_Dmg { get; set; }         // 치명타 피해
        public double CriBonusDmg { get; set; }     // 치명타 시 추가 피해 배율
        public bool CriBonusDmgPerHit { get; set; } // true면 타격당 적용

        // ===== 약점 =====
        public double Wek { get; set; }             // 약점 확률
        public double Wek_Dmg { get; set; }         // 약점 피해
        public double WekBonusDmg { get; set; }     // 약점 시 추가 피해 배율
        public bool WekBonusDmgPerHit { get; set; } // true면 타격당 적용

        // ===== 피해량 =====
        public double Dmg_Dealt { get; set; }       // 피해량%
        public double Dmg_Dealt_Type { get; set; }  // 물리/마법 피해량% (유저가 타입에 맞게 적용)
        public double Dmg_Dealt_Phys { get; set; }  // 물리 피해량% — 물리형 수령자에게만 적용 (TypedDmgDealt)
        public double Dmg_Dealt_Mag { get; set; }   // 마법 피해량% — 마법형 수령자에게만 적용 (TypedDmgDealt)
        /// <summary>수령자 공격 타입에 맞는 타입 한정 피해량% (물리형=Dmg_Dealt_Phys, 마법형=Dmg_Dealt_Mag).
        ///   2026-12-02 유저 지적: 관우 물리 피해량 증가가 마법형 영웅에게 적용되던 버그 — 이전엔 Dmg_Dealt_Type 하나로 타입 구분 없이 들어갔다.</summary>
        public double TypedDmgDealt(AttackType attackType) => attackType == AttackType.Magic ? Dmg_Dealt_Mag : Dmg_Dealt_Phys;
        public double Mark_Energeia { get; set; }   // 표식: 에네르게이아의 포화 (타입피증과 별도 적용)
        public double Mark_Purify { get; set; }     // 마력 정화 (타입피증과 별도 적용)
        public double Dmg_Dealt_Bos { get; set; }   // 보스 피해량%
        public double Dmg_Dealt_1to3 { get; set; }  // 1-3인기 피해량%
        public double Dmg_Dealt_1 { get; set; }  // 1인 공격기 전용 피해량%
        public double Dmg_Dealt_3 { get; set; }  // 3인 공격기 전용 피해량%
        public double Dmg_Dealt_4to5 { get; set; }  // 4-5인기 피해량%

        // ===== 방어 관련 =====
        public double Arm_Pen { get; set; }         // 방어 관통%
        public double Dmg_Rdc { get; set; }         // 받는 피해 감소%
        public double Phys_Dmg_Rdc { get; set; }   // 물리 받피감%
        public double Mag_Dmg_Rdc { get; set; }    // 마법 받피감%
        public double Dmg_Rdc_Multi { get; set; }   // 5인기 받피감%
        public double Blk { get; set; }             // 막기 확률%

        // ===== 기타 =====
        public double Heal_Bonus { get; set; }      // 받는 회복량%
        public double Eff_Res { get; set; }         // 효과 저항%
        public double Eff_Hit { get; set; }         // 효과 적중%
        public double Shield_HpRatio { get; set; }  // 보호막% (최대 HP 비례)
        public double Shield_AtkRatio { get; set; } // 보호막% (시전자 공격력 비례)
        public double Shield_DefRatio { get; set; } // 보호막% (시전자 방어력 비례)
        public double Blessing { get; set; }        // 축복 - 1회 피해 최대 HP% 제한
        public double Coop_Chance { get; set; }     // 협공 발동 확률 가산%
        public double Cooldown_Reduction { get; set; } // 아군 스킬 쿨타임 감소(초)

        /// <summary>
        /// 다른 BuffSet을 현재 세트에 더함
        /// </summary>
        public void Add(BuffSet other)
        {
            if (other == null) return;

            Atk_Rate += other.Atk_Rate;
            MagicAtk_Rate += other.MagicAtk_Rate;
            Def_Rate += other.Def_Rate;
            Hp_Rate += other.Hp_Rate;
            Cri += other.Cri;
            Cri_Dmg += other.Cri_Dmg;
            CriBonusDmg += other.CriBonusDmg;
            Wek += other.Wek;
            Wek_Dmg += other.Wek_Dmg;
            WekBonusDmg += other.WekBonusDmg;
            Dmg_Dealt += other.Dmg_Dealt;
            Dmg_Dealt_Type += other.Dmg_Dealt_Type;
            Dmg_Dealt_Phys += other.Dmg_Dealt_Phys;
            Dmg_Dealt_Mag += other.Dmg_Dealt_Mag;
            Mark_Energeia += other.Mark_Energeia;
            Mark_Purify += other.Mark_Purify;
            Dmg_Dealt_Bos += other.Dmg_Dealt_Bos;
            Dmg_Dealt_1to3 += other.Dmg_Dealt_1to3;
            Dmg_Dealt_1 += other.Dmg_Dealt_1;
            Dmg_Dealt_3 += other.Dmg_Dealt_3;
            Dmg_Dealt_4to5 += other.Dmg_Dealt_4to5;
            Arm_Pen += other.Arm_Pen;
            Dmg_Rdc += other.Dmg_Rdc;
            Phys_Dmg_Rdc += other.Phys_Dmg_Rdc;
            Mag_Dmg_Rdc += other.Mag_Dmg_Rdc;
            Dmg_Rdc_Multi += other.Dmg_Rdc_Multi;
            Blk += other.Blk;
            Heal_Bonus += other.Heal_Bonus;
            Eff_Res += other.Eff_Res;
            Eff_Hit += other.Eff_Hit;
            Shield_HpRatio += other.Shield_HpRatio;
            Shield_AtkRatio += other.Shield_AtkRatio;
            Shield_DefRatio += other.Shield_DefRatio;
            Blessing += other.Blessing;
            Coop_Chance += other.Coop_Chance;
            Cooldown_Reduction += other.Cooldown_Reduction;
        }

        /// <summary>
        /// 같은 속성의 최대값으로 병합 (중복 버프 처리용)
        /// </summary>
        public void MaxMerge(BuffSet other)
        {
            if (other == null) return;

            Atk_Rate = Math.Max(Atk_Rate, other.Atk_Rate);
            MagicAtk_Rate = Math.Max(MagicAtk_Rate, other.MagicAtk_Rate);
            Def_Rate = Math.Max(Def_Rate, other.Def_Rate);
            Hp_Rate = Math.Max(Hp_Rate, other.Hp_Rate);
            Cri = Math.Max(Cri, other.Cri);
            Cri_Dmg = Math.Max(Cri_Dmg, other.Cri_Dmg);
            CriBonusDmg = Math.Max(CriBonusDmg, other.CriBonusDmg);
            Wek = Math.Max(Wek, other.Wek);
            Wek_Dmg = Math.Max(Wek_Dmg, other.Wek_Dmg);
            WekBonusDmg = Math.Max(WekBonusDmg, other.WekBonusDmg);
            Dmg_Dealt = Math.Max(Dmg_Dealt, other.Dmg_Dealt);
            Dmg_Dealt_Type = Math.Max(Dmg_Dealt_Type, other.Dmg_Dealt_Type);
            Dmg_Dealt_Phys = Math.Max(Dmg_Dealt_Phys, other.Dmg_Dealt_Phys);
            Dmg_Dealt_Mag = Math.Max(Dmg_Dealt_Mag, other.Dmg_Dealt_Mag);
            Mark_Energeia = Math.Max(Mark_Energeia, other.Mark_Energeia);
            Mark_Purify = Math.Max(Mark_Purify, other.Mark_Purify);
            Dmg_Dealt_Bos = Math.Max(Dmg_Dealt_Bos, other.Dmg_Dealt_Bos);
            Dmg_Dealt_1to3 = Math.Max(Dmg_Dealt_1to3, other.Dmg_Dealt_1to3);
            Dmg_Dealt_1 = Math.Max(Dmg_Dealt_1, other.Dmg_Dealt_1);
            Dmg_Dealt_3 = Math.Max(Dmg_Dealt_3, other.Dmg_Dealt_3);
            Dmg_Dealt_4to5 = Math.Max(Dmg_Dealt_4to5, other.Dmg_Dealt_4to5);
            Arm_Pen = Math.Max(Arm_Pen, other.Arm_Pen);
            Dmg_Rdc = Math.Max(Dmg_Rdc, other.Dmg_Rdc);
            Phys_Dmg_Rdc = Math.Max(Phys_Dmg_Rdc, other.Phys_Dmg_Rdc);
            Mag_Dmg_Rdc = Math.Max(Mag_Dmg_Rdc, other.Mag_Dmg_Rdc);
            Dmg_Rdc_Multi = Math.Max(Dmg_Rdc_Multi, other.Dmg_Rdc_Multi);
            Blk = Math.Max(Blk, other.Blk);
            Heal_Bonus = Math.Max(Heal_Bonus, other.Heal_Bonus);
            Eff_Res = Math.Max(Eff_Res, other.Eff_Res);
            Eff_Hit = Math.Max(Eff_Hit, other.Eff_Hit);
            Shield_HpRatio = Math.Max(Shield_HpRatio, other.Shield_HpRatio);
            Shield_AtkRatio = Math.Max(Shield_AtkRatio, other.Shield_AtkRatio);
            Shield_DefRatio = Math.Max(Shield_DefRatio, other.Shield_DefRatio);
            Blessing = Math.Max(Blessing, other.Blessing);
            Coop_Chance = Math.Max(Coop_Chance, other.Coop_Chance);
            Cooldown_Reduction = Math.Max(Cooldown_Reduction, other.Cooldown_Reduction);
        }

        /// <summary>
        /// 필드별 덮어쓰기 — other의 0이 아닌 필드만 현재 세트를 대체.
        /// 초월 패시브 버프가 "선언값 = 최종값"으로 동작하게 한다 (예: 기본 Cri 20 → 초월 Cri 100).
        /// other에서 0인 필드는 현재 값을 유지하므로, 초월이 새 스탯을 더하는 경우 합산과 동일하게 동작.
        /// </summary>
        public void Override(BuffSet other)
        {
            if (other == null) return;

            if (other.Atk_Rate != 0) Atk_Rate = other.Atk_Rate;
            if (other.MagicAtk_Rate != 0) MagicAtk_Rate = other.MagicAtk_Rate;
            if (other.Def_Rate != 0) Def_Rate = other.Def_Rate;
            if (other.Hp_Rate != 0) Hp_Rate = other.Hp_Rate;
            if (other.Cri != 0) Cri = other.Cri;
            if (other.Cri_Dmg != 0) Cri_Dmg = other.Cri_Dmg;
            if (other.CriBonusDmg != 0) CriBonusDmg = other.CriBonusDmg;
            if (other.CriBonusDmgPerHit) CriBonusDmgPerHit = other.CriBonusDmgPerHit;
            if (other.Wek != 0) Wek = other.Wek;
            if (other.Wek_Dmg != 0) Wek_Dmg = other.Wek_Dmg;
            if (other.WekBonusDmg != 0) WekBonusDmg = other.WekBonusDmg;
            if (other.WekBonusDmgPerHit) WekBonusDmgPerHit = other.WekBonusDmgPerHit;
            if (other.Dmg_Dealt != 0) Dmg_Dealt = other.Dmg_Dealt;
            if (other.Dmg_Dealt_Type != 0) Dmg_Dealt_Type = other.Dmg_Dealt_Type;
            if (other.Dmg_Dealt_Phys != 0) Dmg_Dealt_Phys = other.Dmg_Dealt_Phys;
            if (other.Dmg_Dealt_Mag != 0) Dmg_Dealt_Mag = other.Dmg_Dealt_Mag;
            if (other.Mark_Energeia != 0) Mark_Energeia = other.Mark_Energeia;
            if (other.Mark_Purify != 0) Mark_Purify = other.Mark_Purify;
            if (other.Dmg_Dealt_Bos != 0) Dmg_Dealt_Bos = other.Dmg_Dealt_Bos;
            if (other.Dmg_Dealt_1to3 != 0) Dmg_Dealt_1to3 = other.Dmg_Dealt_1to3;
            if (other.Dmg_Dealt_1 != 0) Dmg_Dealt_1 = other.Dmg_Dealt_1;
            if (other.Dmg_Dealt_3 != 0) Dmg_Dealt_3 = other.Dmg_Dealt_3;
            if (other.Dmg_Dealt_4to5 != 0) Dmg_Dealt_4to5 = other.Dmg_Dealt_4to5;
            if (other.Arm_Pen != 0) Arm_Pen = other.Arm_Pen;
            if (other.Dmg_Rdc != 0) Dmg_Rdc = other.Dmg_Rdc;
            if (other.Phys_Dmg_Rdc != 0) Phys_Dmg_Rdc = other.Phys_Dmg_Rdc;
            if (other.Mag_Dmg_Rdc != 0) Mag_Dmg_Rdc = other.Mag_Dmg_Rdc;
            if (other.Dmg_Rdc_Multi != 0) Dmg_Rdc_Multi = other.Dmg_Rdc_Multi;
            if (other.Blk != 0) Blk = other.Blk;
            if (other.Heal_Bonus != 0) Heal_Bonus = other.Heal_Bonus;
            if (other.Eff_Res != 0) Eff_Res = other.Eff_Res;
            if (other.Eff_Hit != 0) Eff_Hit = other.Eff_Hit;
            if (other.Shield_HpRatio != 0) Shield_HpRatio = other.Shield_HpRatio;
            if (other.Shield_AtkRatio != 0) Shield_AtkRatio = other.Shield_AtkRatio;
            if (other.Shield_DefRatio != 0) Shield_DefRatio = other.Shield_DefRatio;
            if (other.Blessing != 0) Blessing = other.Blessing;
            if (other.Coop_Chance != 0) Coop_Chance = other.Coop_Chance;
            if (other.Cooldown_Reduction != 0) Cooldown_Reduction = other.Cooldown_Reduction;
        }

        /// <summary>
        /// 복사본 생성
        /// </summary>
        public virtual BuffSet Clone()
        {
            return new BuffSet
            {
                Atk_Rate = Atk_Rate,
                MagicAtk_Rate = MagicAtk_Rate,
                Def_Rate = Def_Rate,
                Hp_Rate = Hp_Rate,
                Cri = Cri,
                Cri_Dmg = Cri_Dmg,
                CriBonusDmg = CriBonusDmg,
                CriBonusDmgPerHit = CriBonusDmgPerHit,
                Wek = Wek,
                Wek_Dmg = Wek_Dmg,
                WekBonusDmg = WekBonusDmg,
                Dmg_Dealt = Dmg_Dealt,
                Dmg_Dealt_Type = Dmg_Dealt_Type,
                Dmg_Dealt_Phys = Dmg_Dealt_Phys,
                Dmg_Dealt_Mag = Dmg_Dealt_Mag,
                Mark_Energeia = Mark_Energeia,
                Mark_Purify = Mark_Purify,
                Dmg_Dealt_Bos = Dmg_Dealt_Bos,
                Dmg_Dealt_1to3 = Dmg_Dealt_1to3,
                Dmg_Dealt_1 = Dmg_Dealt_1,
                Dmg_Dealt_3 = Dmg_Dealt_3,
                Dmg_Dealt_4to5 = Dmg_Dealt_4to5,
                Arm_Pen = Arm_Pen,
                Dmg_Rdc = Dmg_Rdc,
                Phys_Dmg_Rdc = Phys_Dmg_Rdc,
                Mag_Dmg_Rdc = Mag_Dmg_Rdc,
                Dmg_Rdc_Multi = Dmg_Rdc_Multi,
                Blk = Blk,
                Heal_Bonus = Heal_Bonus,
                Eff_Res = Eff_Res,
                Eff_Hit = Eff_Hit,
                Shield_HpRatio = Shield_HpRatio,
                Shield_AtkRatio = Shield_AtkRatio,
                Shield_DefRatio = Shield_DefRatio,
                Blessing = Blessing,
                Coop_Chance = Coop_Chance,
                Cooldown_Reduction = Cooldown_Reduction,
            };
        }

        /// <summary>
        /// 모든 값 초기화
        /// </summary>
        public void Clear()
        {
            Atk_Rate = 0;
            MagicAtk_Rate = 0;
            Def_Rate = 0;
            Hp_Rate = 0;
            Cri = 0;
            Cri_Dmg = 0;
            CriBonusDmg = 0;
            CriBonusDmgPerHit = false;
            Wek = 0;
            Wek_Dmg = 0;
            WekBonusDmg = 0;
            Dmg_Dealt = 0;
            Dmg_Dealt_Type = 0;
            Dmg_Dealt_Phys = 0;
            Dmg_Dealt_Mag = 0;
            Mark_Energeia = 0;
            Mark_Purify = 0;
            Dmg_Dealt_Bos = 0;
            Dmg_Dealt_1to3 = 0;
            Dmg_Dealt_1 = 0;
            Dmg_Dealt_3 = 0;
            Dmg_Dealt_4to5 = 0;
            Arm_Pen = 0;
            Dmg_Rdc = 0;
            Phys_Dmg_Rdc = 0;
            Mag_Dmg_Rdc = 0;
            Dmg_Rdc_Multi = 0;
            Blk = 0;
            Heal_Bonus = 0;
            Eff_Res = 0;
            Eff_Hit = 0;
            Shield_HpRatio = 0;
            Shield_AtkRatio = 0;
            Shield_DefRatio = 0;
            Blessing = 0;
            Coop_Chance = 0;
            Cooldown_Reduction = 0;
        }
    }

    /// <summary>
    /// 상시 버프 (파티버프, 자버프 등 - 같은 타입끼리 MaxMerge)
    /// </summary>
    public class PermanentBuff : BuffSet
    {
        public override BuffSet Clone()
        {
            return new PermanentBuff
            {
                Atk_Rate = Atk_Rate,
                MagicAtk_Rate = MagicAtk_Rate,
                Def_Rate = Def_Rate,
                Hp_Rate = Hp_Rate,
                Cri = Cri,
                Cri_Dmg = Cri_Dmg,
                CriBonusDmg = CriBonusDmg,
                CriBonusDmgPerHit = CriBonusDmgPerHit,
                Wek = Wek,
                Wek_Dmg = Wek_Dmg,
                WekBonusDmg = WekBonusDmg,
                Dmg_Dealt = Dmg_Dealt,
                Dmg_Dealt_Type = Dmg_Dealt_Type,
                Dmg_Dealt_Phys = Dmg_Dealt_Phys,
                Dmg_Dealt_Mag = Dmg_Dealt_Mag,
                Mark_Energeia = Mark_Energeia,
                Mark_Purify = Mark_Purify,
                Dmg_Dealt_Bos = Dmg_Dealt_Bos,
                Dmg_Dealt_1to3 = Dmg_Dealt_1to3,
                Dmg_Dealt_1 = Dmg_Dealt_1,
                Dmg_Dealt_3 = Dmg_Dealt_3,
                Dmg_Dealt_4to5 = Dmg_Dealt_4to5,
                Arm_Pen = Arm_Pen,
                Dmg_Rdc = Dmg_Rdc,
                Phys_Dmg_Rdc = Phys_Dmg_Rdc,
                Mag_Dmg_Rdc = Mag_Dmg_Rdc,
                Dmg_Rdc_Multi = Dmg_Rdc_Multi,
                Blk = Blk,
                Heal_Bonus = Heal_Bonus,
                Eff_Res = Eff_Res,
                Eff_Hit = Eff_Hit,
                Shield_HpRatio = Shield_HpRatio,
                Shield_AtkRatio = Shield_AtkRatio,
                Shield_DefRatio = Shield_DefRatio,
                Blessing = Blessing,
                Coop_Chance = Coop_Chance,
                Cooldown_Reduction = Cooldown_Reduction,
            };
        }

        /// <summary>
        /// TimedBuff를 PermanentBuff로 암시적 변환
        /// </summary>
        public static implicit operator PermanentBuff(TimedBuff timedBuff)
        {
            if (timedBuff == null) return null;

            return new PermanentBuff
            {
                Atk_Rate = timedBuff.Atk_Rate,
                MagicAtk_Rate = timedBuff.MagicAtk_Rate,
                Def_Rate = timedBuff.Def_Rate,
                Hp_Rate = timedBuff.Hp_Rate,
                Cri = timedBuff.Cri,
                Cri_Dmg = timedBuff.Cri_Dmg,
                CriBonusDmg = timedBuff.CriBonusDmg,
                CriBonusDmgPerHit = timedBuff.CriBonusDmgPerHit,
                Wek = timedBuff.Wek,
                Wek_Dmg = timedBuff.Wek_Dmg,
                WekBonusDmg = timedBuff.WekBonusDmg,
                Dmg_Dealt = timedBuff.Dmg_Dealt,
                Dmg_Dealt_Type = timedBuff.Dmg_Dealt_Type,
                Dmg_Dealt_Phys = timedBuff.Dmg_Dealt_Phys,
                Dmg_Dealt_Mag = timedBuff.Dmg_Dealt_Mag,
                Mark_Energeia = timedBuff.Mark_Energeia,
                Mark_Purify = timedBuff.Mark_Purify,
                Dmg_Dealt_Bos = timedBuff.Dmg_Dealt_Bos,
                Dmg_Dealt_1to3 = timedBuff.Dmg_Dealt_1to3,
                Dmg_Dealt_1 = timedBuff.Dmg_Dealt_1,
                Dmg_Dealt_3 = timedBuff.Dmg_Dealt_3,
                Dmg_Dealt_4to5 = timedBuff.Dmg_Dealt_4to5,
                Arm_Pen = timedBuff.Arm_Pen,
                Dmg_Rdc = timedBuff.Dmg_Rdc,
                Phys_Dmg_Rdc = timedBuff.Phys_Dmg_Rdc,
                Mag_Dmg_Rdc = timedBuff.Mag_Dmg_Rdc,
                Dmg_Rdc_Multi = timedBuff.Dmg_Rdc_Multi,
                Blk = timedBuff.Blk,
                Heal_Bonus = timedBuff.Heal_Bonus,
                Eff_Res = timedBuff.Eff_Res,
                Eff_Hit = timedBuff.Eff_Hit,
                Shield_HpRatio = timedBuff.Shield_HpRatio,
                Shield_AtkRatio = timedBuff.Shield_AtkRatio,
                Shield_DefRatio = timedBuff.Shield_DefRatio,
                Blessing = timedBuff.Blessing,
                Coop_Chance = timedBuff.Coop_Chance,
                Cooldown_Reduction = timedBuff.Cooldown_Reduction,
            };
        }
    }

    /// <summary>
    /// 턴제 버프 (액티브 스킬, 조건부 패시브 등 - 같은 타입끼리 MaxMerge)
    /// </summary>
    public class TimedBuff : BuffSet
    {
        public override BuffSet Clone()
        {
            return new TimedBuff
            {
                Atk_Rate = Atk_Rate,
                MagicAtk_Rate = MagicAtk_Rate,
                Def_Rate = Def_Rate,
                Hp_Rate = Hp_Rate,
                Cri = Cri,
                Cri_Dmg = Cri_Dmg,
                CriBonusDmg = CriBonusDmg,
                CriBonusDmgPerHit = CriBonusDmgPerHit,
                Wek = Wek,
                Wek_Dmg = Wek_Dmg,
                WekBonusDmg = WekBonusDmg,
                Dmg_Dealt = Dmg_Dealt,
                Dmg_Dealt_Type = Dmg_Dealt_Type,
                Dmg_Dealt_Phys = Dmg_Dealt_Phys,
                Dmg_Dealt_Mag = Dmg_Dealt_Mag,
                Mark_Energeia = Mark_Energeia,
                Mark_Purify = Mark_Purify,
                Dmg_Dealt_Bos = Dmg_Dealt_Bos,
                Dmg_Dealt_1to3 = Dmg_Dealt_1to3,
                Dmg_Dealt_1 = Dmg_Dealt_1,
                Dmg_Dealt_3 = Dmg_Dealt_3,
                Dmg_Dealt_4to5 = Dmg_Dealt_4to5,
                Arm_Pen = Arm_Pen,
                Dmg_Rdc = Dmg_Rdc,
                Phys_Dmg_Rdc = Phys_Dmg_Rdc,
                Mag_Dmg_Rdc = Mag_Dmg_Rdc,
                Dmg_Rdc_Multi = Dmg_Rdc_Multi,
                Blk = Blk,
                Heal_Bonus = Heal_Bonus,
                Eff_Res = Eff_Res,
                Eff_Hit = Eff_Hit,
                Shield_HpRatio = Shield_HpRatio,
                Shield_AtkRatio = Shield_AtkRatio,
                Shield_DefRatio = Shield_DefRatio,
                Blessing = Blessing,
                Coop_Chance = Coop_Chance,
                Cooldown_Reduction = Cooldown_Reduction,
            };
        }
    }
}