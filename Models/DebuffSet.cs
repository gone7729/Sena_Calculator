using System;

namespace GameDamageCalculator.Models
{
    /// <summary>
    /// 디버프 (적에게 부여하는 약화 효과)
    /// </summary>
    public class DebuffSet
    {
        // ===== 방어 관련 =====
        public double Def_Reduction { get; set; }       // 방어력 감소%
        public double Blk_Red { get; set; }             // 막기 확률 감소%

        // ===== 피해 관련 =====
        public double Dmg_Taken_Increase { get; set; }       // 받는 피해 증가% (전체)
        public double Phys_Dmg_Taken_Increase { get; set; }  // 받는 물리 피해 증가%
        public double Mag_Dmg_Taken_Increase { get; set; }   // 받는 마법 피해 증가%
        public double Vulnerability { get; set; }       // 취약%
        public double Boss_Vulnerability { get; set; }  // 보스 취약%
        public double Dmg_Reduction { get; set; }       // 주는 피해량 감소%
        public double Cri_Dmg_Reduction { get; set; }   // 치명타 피해 감소%

        // ===== 스탯 감소 =====
        public double Atk_Reduction { get; set; }       // 물리 공격력 감소%
        public double MagicAtk_Reduction { get; set; }  // 마법 공격력 감소%
        public double Spd_Reduction { get; set; }       // 속도 감소%
        public double Cri_Reduction { get; set; }       // 치명타 확률 감소%
        public double Wek_Reduction { get; set; }       // 약점 공격 확률 감소%

        // ===== 기타 =====
        public double Cooldown_Increase { get; set; }   // 적 스킬 쿨타임 증가(초)

        // ===== 회복 관련 =====
        public double Heal_Reduction { get; set; }      // 회복량 감소%
        public double Unrecover { get; set; }           // 회복불가

        // ===== 효과 관련 =====
        public double Eff_Red { get; set; }             // 효과 저항 감소%
        public double Eff_Hit_Red { get; set; }         // 효과 적용률(적중) 감소%

        /// <summary>디버프 종류(수치 필드) 목록 — 종류별 덮어쓰기 판정(EffectManager.ResolveTimedDebuffOverwrite)용.</summary>
        public static readonly System.Reflection.PropertyInfo[] ValueProps =
            System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(typeof(DebuffSet).GetProperties(),
                p => p.PropertyType == typeof(double) && p.CanRead && p.CanWrite && p.DeclaringType == typeof(DebuffSet)));

        /// <summary>
        /// 다른 DebuffSet을 현재 세트에 더함
        /// </summary>
        public void Add(DebuffSet other)
        {
            if (other == null) return;

            Def_Reduction += other.Def_Reduction;
            Dmg_Taken_Increase += other.Dmg_Taken_Increase;
            Phys_Dmg_Taken_Increase += other.Phys_Dmg_Taken_Increase;
            Mag_Dmg_Taken_Increase += other.Mag_Dmg_Taken_Increase;
            Vulnerability += other.Vulnerability;
            Boss_Vulnerability += other.Boss_Vulnerability;
            Atk_Reduction += other.Atk_Reduction;
            MagicAtk_Reduction += other.MagicAtk_Reduction;
            Spd_Reduction += other.Spd_Reduction;
            Cri_Reduction += other.Cri_Reduction;
            Wek_Reduction += other.Wek_Reduction;
            Cooldown_Increase += other.Cooldown_Increase;
            Dmg_Reduction += other.Dmg_Reduction;
            Cri_Dmg_Reduction += other.Cri_Dmg_Reduction;
            Heal_Reduction += other.Heal_Reduction;
            Unrecover += other.Unrecover;
            Eff_Red += other.Eff_Red;
            Eff_Hit_Red += other.Eff_Hit_Red;
            Blk_Red += other.Blk_Red;
        }

        /// <summary>
        /// 필드별 덮어쓰기 — other의 0이 아닌 필드만 현재 세트를 대체.
        /// 펫 스킬강화가 "변경값 = 최종값"으로 동작하게 한다 (예: 보스취약 26% → 강화 30%로 변경).
        /// </summary>
        public void Override(DebuffSet other)
        {
            if (other == null) return;

            if (other.Def_Reduction != 0) Def_Reduction = other.Def_Reduction;
            if (other.Blk_Red != 0) Blk_Red = other.Blk_Red;
            if (other.Dmg_Taken_Increase != 0) Dmg_Taken_Increase = other.Dmg_Taken_Increase;
            if (other.Phys_Dmg_Taken_Increase != 0) Phys_Dmg_Taken_Increase = other.Phys_Dmg_Taken_Increase;
            if (other.Mag_Dmg_Taken_Increase != 0) Mag_Dmg_Taken_Increase = other.Mag_Dmg_Taken_Increase;
            if (other.Vulnerability != 0) Vulnerability = other.Vulnerability;
            if (other.Boss_Vulnerability != 0) Boss_Vulnerability = other.Boss_Vulnerability;
            if (other.Dmg_Reduction != 0) Dmg_Reduction = other.Dmg_Reduction;
            if (other.Cri_Dmg_Reduction != 0) Cri_Dmg_Reduction = other.Cri_Dmg_Reduction;
            if (other.Atk_Reduction != 0) Atk_Reduction = other.Atk_Reduction;
            if (other.MagicAtk_Reduction != 0) MagicAtk_Reduction = other.MagicAtk_Reduction;
            if (other.Spd_Reduction != 0) Spd_Reduction = other.Spd_Reduction;
            if (other.Cri_Reduction != 0) Cri_Reduction = other.Cri_Reduction;
            if (other.Wek_Reduction != 0) Wek_Reduction = other.Wek_Reduction;
            if (other.Cooldown_Increase != 0) Cooldown_Increase = other.Cooldown_Increase;
            if (other.Heal_Reduction != 0) Heal_Reduction = other.Heal_Reduction;
            if (other.Unrecover != 0) Unrecover = other.Unrecover;
            if (other.Eff_Red != 0) Eff_Red = other.Eff_Red;
            if (other.Eff_Hit_Red != 0) Eff_Hit_Red = other.Eff_Hit_Red;
        }

        /// <summary>
        /// 같은 속성의 최대값으로 병합 (중복 디버프 처리용)
        /// </summary>
        public void MaxMerge(DebuffSet other)
        {
            if (other == null) return;

            Def_Reduction = Math.Max(Def_Reduction, other.Def_Reduction);
            Dmg_Taken_Increase = Math.Max(Dmg_Taken_Increase, other.Dmg_Taken_Increase);
            Phys_Dmg_Taken_Increase = Math.Max(Phys_Dmg_Taken_Increase, other.Phys_Dmg_Taken_Increase);
            Mag_Dmg_Taken_Increase = Math.Max(Mag_Dmg_Taken_Increase, other.Mag_Dmg_Taken_Increase);
            Vulnerability = Math.Max(Vulnerability, other.Vulnerability);
            Boss_Vulnerability = Math.Max(Boss_Vulnerability, other.Boss_Vulnerability);
            Atk_Reduction = Math.Max(Atk_Reduction, other.Atk_Reduction);
            MagicAtk_Reduction = Math.Max(MagicAtk_Reduction, other.MagicAtk_Reduction);
            Spd_Reduction = Math.Max(Spd_Reduction, other.Spd_Reduction);
            Cri_Reduction = Math.Max(Cri_Reduction, other.Cri_Reduction);
            Wek_Reduction = Math.Max(Wek_Reduction, other.Wek_Reduction);
            Cooldown_Increase = Math.Max(Cooldown_Increase, other.Cooldown_Increase);
            Dmg_Reduction = Math.Max(Dmg_Reduction, other.Dmg_Reduction);
            Cri_Dmg_Reduction = Math.Max(Cri_Dmg_Reduction, other.Cri_Dmg_Reduction);
            Heal_Reduction = Math.Max(Heal_Reduction, other.Heal_Reduction);
            Unrecover = Math.Max(Unrecover, other.Unrecover);
            Eff_Red = Math.Max(Eff_Red, other.Eff_Red);
            Eff_Hit_Red = Math.Max(Eff_Hit_Red, other.Eff_Hit_Red);
            Blk_Red = Math.Max(Blk_Red, other.Blk_Red);
        }

        /// <summary>
        /// 복사본 생성
        /// </summary>
        public virtual DebuffSet Clone()
        {
            return new DebuffSet
            {
                Def_Reduction = Def_Reduction,
                Dmg_Taken_Increase = Dmg_Taken_Increase,
                Phys_Dmg_Taken_Increase = Phys_Dmg_Taken_Increase,
                Mag_Dmg_Taken_Increase = Mag_Dmg_Taken_Increase,
                Vulnerability = Vulnerability,
                Boss_Vulnerability = Boss_Vulnerability,
                Atk_Reduction = Atk_Reduction,
                MagicAtk_Reduction = MagicAtk_Reduction,
                Spd_Reduction = Spd_Reduction,
                Cri_Reduction = Cri_Reduction,
                Wek_Reduction = Wek_Reduction,
                Cooldown_Increase = Cooldown_Increase,
                Dmg_Reduction = Dmg_Reduction,
                Cri_Dmg_Reduction = Cri_Dmg_Reduction,
                Heal_Reduction = Heal_Reduction,
                Unrecover = Unrecover,
                Eff_Red = Eff_Red,
                Eff_Hit_Red = Eff_Hit_Red,
                Blk_Red = Blk_Red,
            };
        }

        /// <summary>
        /// 모든 값 초기화
        /// </summary>
        public void Clear()
        {
            Def_Reduction = 0;
            Dmg_Taken_Increase = 0;
            Phys_Dmg_Taken_Increase = 0;
            Mag_Dmg_Taken_Increase = 0;
            Vulnerability = 0;
            Boss_Vulnerability = 0;
            Atk_Reduction = 0;
            MagicAtk_Reduction = 0;
            Spd_Reduction = 0;
            Cri_Reduction = 0;
            Wek_Reduction = 0;
            Cooldown_Increase = 0;
            Dmg_Reduction = 0;
            Cri_Dmg_Reduction = 0;
            Heal_Reduction = 0;
            Unrecover = 0;
            Eff_Red = 0;
            Eff_Hit_Red = 0;
            Blk_Red = 0;
        }

        /// <summary>
        /// 공격자 타입에 맞는 받는 피해 증가 합산 (일반 받피증 + 물리/마법 받피증)
        /// </summary>
        public double GetEffectiveDmgTakenIncrease(AttackType attackType)
        {
            return Dmg_Taken_Increase
                + (attackType == AttackType.Magic ? Mag_Dmg_Taken_Increase : Phys_Dmg_Taken_Increase);
        }
    }

    /// <summary>
    /// 상시 디버프 (패시브 등 - 같은 타입끼리 MaxMerge)
    /// </summary>
    public class PermanentDebuff : DebuffSet
    {
        public override DebuffSet Clone()
        {
            return new PermanentDebuff
            {
                Def_Reduction = Def_Reduction,
                Dmg_Taken_Increase = Dmg_Taken_Increase,
                Phys_Dmg_Taken_Increase = Phys_Dmg_Taken_Increase,
                Mag_Dmg_Taken_Increase = Mag_Dmg_Taken_Increase,
                Vulnerability = Vulnerability,
                Boss_Vulnerability = Boss_Vulnerability,
                Atk_Reduction = Atk_Reduction,
                MagicAtk_Reduction = MagicAtk_Reduction,
                Spd_Reduction = Spd_Reduction,
                Cri_Reduction = Cri_Reduction,
                Wek_Reduction = Wek_Reduction,
                Cooldown_Increase = Cooldown_Increase,
                Dmg_Reduction = Dmg_Reduction,
                Cri_Dmg_Reduction = Cri_Dmg_Reduction,
                Heal_Reduction = Heal_Reduction,
                Unrecover = Unrecover,
                Eff_Red = Eff_Red,
                Eff_Hit_Red = Eff_Hit_Red,
                Blk_Red = Blk_Red,
            };
        }
    }

    /// <summary>
    /// 턴제 디버프 (스킬 등 - 같은 타입끼리 MaxMerge)
    /// </summary>
    public class TimedDebuff : DebuffSet
    {
        public override DebuffSet Clone()
        {
            return new TimedDebuff
            {
                Def_Reduction = Def_Reduction,
                Dmg_Taken_Increase = Dmg_Taken_Increase,
                Phys_Dmg_Taken_Increase = Phys_Dmg_Taken_Increase,
                Mag_Dmg_Taken_Increase = Mag_Dmg_Taken_Increase,
                Vulnerability = Vulnerability,
                Boss_Vulnerability = Boss_Vulnerability,
                Atk_Reduction = Atk_Reduction,
                MagicAtk_Reduction = MagicAtk_Reduction,
                Spd_Reduction = Spd_Reduction,
                Cri_Reduction = Cri_Reduction,
                Wek_Reduction = Wek_Reduction,
                Cooldown_Increase = Cooldown_Increase,
                Dmg_Reduction = Dmg_Reduction,
                Cri_Dmg_Reduction = Cri_Dmg_Reduction,
                Heal_Reduction = Heal_Reduction,
                Unrecover = Unrecover,
                Eff_Red = Eff_Red,
                Eff_Hit_Red = Eff_Hit_Red,
                Blk_Red = Blk_Red,
            };
        }
    }
}