using System;
using System.Collections.Generic;
using GameDamageCalculator.Models;
using GameDamageCalculator.Models.Effects;

namespace GameDamageCalculator.Services
{
    /// <summary>
    /// "대상이 보유한 디버프 1개당 피해량 증가"(PerEnemyDebuffDmgBonus) 효과를 추출.
    ///
    /// 게임 룰(실측 2026-12-07, 세인):
    ///  - 디버프 1개당 N% = 그 공격의 **스킬 배율에 더한다**(DamageCalculator가 소비). 피해 증가 합이 아니다.
    ///  - 스킬에 붙은 효과(세인 귀신 베기 6초월 50%, 레긴레이프 9%, 탄지로 4%)는 그 스킬에만.
    ///  - 패시브에 붙은 효과(세인 2초월 20%)는 **패시브 자체 공격(N회 공격마다 추가 피해)에만** 적용 —
    ///    평타·액티브에는 붙지 않는다(평타 치명 94,921·귀신 베기 1,093,777 둘 다 패시브 몫 0에서 일치).
    /// </summary>
    public static class PerDebuffBonusExtractor
    {
        public readonly struct Result
        {
            public double PercentPerDebuff { get; }
            public int MaxStacks { get; }
            public Result(double percent, int max) { PercentPerDebuff = percent; MaxStacks = max; }
            public static Result Empty => new Result(0, 0);
            public bool IsActive => PercentPerDebuff > 0 && MaxStacks > 0;
        }

        /// <summary>지금 쓰는 스킬에 붙은 디버프당 보너스. 패시브 몫은 넣지 않는다(FromPassive — 패시브 자체 공격 전용).</summary>
        public static Result From(Character character, Skill currentSkill,
            bool isEnhanced, int transcendLevel, bool isAwakened = false)
            => ExtractFromSkill(currentSkill, isEnhanced, transcendLevel, isAwakened);

        /// <summary>패시브에 붙은 디버프당 보너스 — 패시브 자체 공격(추가 피해)의 배율에만 더한다.</summary>
        public static Result FromPassive(Passive passive, bool isEnhanced, int transcendLevel)
            => ExtractFromPassive(passive, isEnhanced, transcendLevel);

        /// <summary>패시브 자체 공격용 합성 스킬에 넣을 효과(없으면 null).</summary>
        public static List<SkillEffect> ToSkillEffects(Result r)
            => r.IsActive
                ? new List<SkillEffect> { new SkillEffect { Target = EffectTarget.Self, Type = SkillEffectType.PerEnemyDebuffDmgBonus, PercentPerDebuff = r.PercentPerDebuff, MaxDebuffStacks = r.MaxStacks } }
                : null;

        private static Result ExtractFromPassive(Passive passive, bool isEnhanced, int transcendLevel)
        {
            if (passive == null) return Result.Empty;

            double percent = 0;
            int max = 0;

            var levelData = passive.GetLevelData(isEnhanced);
            ScanPersistent(levelData?.Effects, ref percent, ref max);

            var transcend = passive.GetTranscendBonus(transcendLevel);
            ScanPersistent(transcend?.Effects, ref percent, ref max);

            return new Result(percent, max);
        }

        private static Result ExtractFromSkill(Skill skill, bool isEnhanced, int transcendLevel, bool isAwakened = false)
        {
            if (skill == null) return Result.Empty;

            double percent = 0;
            int max = 0;

            var levelData = skill.GetLevelData(isEnhanced, isAwakened);
            ScanSkill(levelData?.Effects, ref percent, ref max);

            var transcend = skill.GetTranscendBonus(transcendLevel);
            ScanSkill(transcend?.Effects, ref percent, ref max);

            return new Result(percent, max);
        }

        private static void ScanPersistent(List<PersistentEffect> effects, ref double percent, ref int max)
        {
            if (effects == null) return;
            foreach (var e in effects)
            {
                if (e.Type != PersistentEffectType.PerEnemyDebuffDmgBonus) continue;
                // 시전자 본인/파티 한정 (적 대상 효과는 의미 없음)
                if (e.Target != EffectTarget.Self && e.Target != EffectTarget.Party && e.Target != EffectTarget.SingleAlly)
                    continue;
                if (e.PercentPerDebuff > percent) percent = e.PercentPerDebuff;
                if (e.MaxDebuffStacks > max) max = e.MaxDebuffStacks;
            }
        }

        private static void ScanSkill(List<SkillEffect> effects, ref double percent, ref int max)
        {
            if (effects == null) return;
            foreach (var e in effects)
            {
                if (e.Type != SkillEffectType.PerEnemyDebuffDmgBonus) continue;
                // 대상 표기는 데이터마다 다르다(세인 = 자신, 레긴레이프·탄지로 = 적) — 어느 쪽이든 이 스킬의 배율 보너스.
                if (e.PercentPerDebuff > percent) percent = e.PercentPerDebuff;
                if (e.MaxDebuffStacks > max) max = e.MaxDebuffStacks;
            }
        }

        /// <summary>
        /// 단순 합산 헬퍼: 디버프 개수와 효과를 받아 배율에 더할 %를 반환.
        /// </summary>
        public static double Resolve(Result result, int debuffCount)
        {
            if (!result.IsActive || debuffCount <= 0) return 0;
            int effectiveCount = Math.Min(debuffCount, result.MaxStacks);
            return result.PercentPerDebuff * effectiveCount;
        }
    }

    /// <summary>
    /// DebuffSet에서 게임 표기 기준 활성 디버프 필드 수 카운트.
    /// MainWindow 단독 계산 시 사용 (BattleSimulator는 EffectManager.GetActiveDebuffCount 사용).
    /// </summary>
    public static class DebuffCounter
    {
        public static int CountFields(DebuffSet d)
        {
            if (d == null) return 0;
            int n = 0;
            if (d.Def_Reduction > 0) n++;
            if (d.Atk_Reduction > 0) n++;
            if (d.Spd_Reduction > 0) n++;
            if (d.Dmg_Reduction > 0) n++;
            if (d.Cri_Dmg_Reduction > 0) n++;
            if (d.Heal_Reduction > 0) n++;
            if (d.Unrecover > 0) n++;
            if (d.Eff_Red > 0) n++;
            if (d.Eff_Hit_Red > 0) n++;
            if (d.Blk_Red > 0) n++;
            if (d.Dmg_Taken_Increase > 0) n++;
            if (d.Phys_Dmg_Taken_Increase > 0) n++;
            if (d.Mag_Dmg_Taken_Increase > 0) n++;
            if (d.Vulnerability > 0) n++;
            if (d.Boss_Vulnerability > 0) n++;
            return n;
        }
    }
}
