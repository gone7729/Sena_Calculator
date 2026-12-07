using System;
using System.Collections.Generic;
using System.Linq;
using GameDamageCalculator.Models;
using GameDamageCalculator.Models.Effects;

namespace GameDamageCalculator.Services
{
    /// <summary>
    /// 통합 효과 관리자
    /// BattleEffect 인스턴스를 수집하고, StatCalculator/DamageCalculator가 사용하는
    /// 형태(BuffSet/DebuffSet)로 집계하여 반환.
    /// 게임 룰: 한 묶음(상시/턴제/펫) 안에서 같은 BuffSet 필드는 가장 높은 값만 살아남고(MaxMerge),
    /// 묶음 사이는 합산(Add).
    /// </summary>
    public class EffectManager
    {
        private readonly List<BattleEffect> _effects = new();

        /// <summary>활성 효과 수</summary>
        public int Count => _effects.Count;

        /// <summary>효과 추가</summary>
        public void AddEffect(BattleEffect effect)
        {
            if (effect != null)
                _effects.Add(effect);
        }

        /// <summary>효과 리스트 추가</summary>
        public void AddEffects(IEnumerable<BattleEffect> effects)
        {
            if (effects != null)
                _effects.AddRange(effects);
        }

        /// <summary>모든 효과 제거</summary>
        public void Clear() => _effects.Clear();

        /// <summary>특정 출처의 효과 제거</summary>
        public void RemoveBySource(string sourceName)
        {
            _effects.RemoveAll(e => e.SourceName == sourceName);
        }

        /// <summary>
        /// 턴제 디버프 덮어쓰기 규칙(유저 확인 2026-12-06): 같은 종류의 디버프가 이미 걸려 있으면
        ///   **이미 적용된 값이 새 값보다 낮을 때만** 새 디버프가 덮어쓴다. 기존 값이 같거나 높으면 새 디버프의 그 종류는 들어가지 않는다
        ///   (지속 턴도 갱신되지 않음). 덮어쓰면 기존 것의 그 종류는 사라진다(나중에 되살아나지 않음).
        /// 종류 = DebuffSet 수치 필드 단위. 대상 = sourcePrefix로 시작하는 턴제(비상시) 효과만(스킬 디버프 — 값이 효과마다 복제돼 있어 고쳐 써도 안전).
        /// incoming에서 들어가지 못한 종류는 0으로 지운다. 반환 = 들어갈 종류가 하나라도 남았는가.
        /// 같은 디버프(같은 시전자·같은 스킬 = 같은 sourceId)를 다시 걸면 갱신된다 — 기존 것을 지우고 새로 건다(유저 확인 2026-12-06).
        ///   예) 샤오 정기흡공 방깎39[5턴, 1인]가 2턴 남은 적에게 파이 3인기 방깎 20몇%를 쓰면 그 적은 샤오 것이 남고 파이 것은 안 들어간다.
        ///       방깎이 없던 나머지 두 적에게는 파이 것이 들어간다(적마다 따로 판정).
        /// equalRefreshes=true면 다른 출처의 같은 값도 덮어쓴다 — 기본 false("낮을 때만").
        /// </summary>
        public bool ResolveTimedDebuffOverwrite(DebuffSet incoming, string sourcePrefix, string sourceId, bool equalRefreshes)
        {
            _effects.RemoveAll(e => e.SourceName == sourceId);   // 같은 디버프 재적용 = 갱신
            var existing = _effects.Where(e => e.DebuffValues != null && !e.IsExpired && !e.IsPermanent
                && e.SourceName != null && e.SourceName.StartsWith(sourcePrefix)).ToList();
            bool any = false;
            foreach (var p in DebuffSet.ValueProps)
            {
                double nv = (double)p.GetValue(incoming);
                if (nv <= 0) continue;
                double ex = 0;
                foreach (var e in existing) ex = Math.Max(ex, (double)p.GetValue(e.DebuffValues));
                bool overwrite = ex <= 0 || ex < nv || (equalRefreshes && ex == nv);
                if (!overwrite) { p.SetValue(incoming, 0.0); continue; }
                foreach (var e in existing)
                    if ((double)p.GetValue(e.DebuffValues) > 0) p.SetValue(e.DebuffValues, 0.0);
                any = true;
            }
            foreach (var e in existing)
                if (DebuffSet.ValueProps.All(p => (double)p.GetValue(e.DebuffValues) <= 0)) _effects.Remove(e);
            return any;
        }

        /// <summary>디버프(스탯 감소 또는 CC 상태이상)를 최대 count개 제거(아군 디버프 해제용). 제거 수 반환.</summary>
        public int RemoveDebuffs(int count)
        {
            int removed = 0;
            for (int i = _effects.Count - 1; i >= 0 && removed < count; i--)
            {
                var e = _effects[i];
                if (e.IsExpired) continue;
                // 디버프 = 스탯 디버프 또는 부정 상태이상. StatusType은 nullable이라 `!= None` 비교는 일반 버프(null)까지
                //   디버프로 오판했음 → 미호 살육의춤 "후열 디버프 해제"가 나타의 장비강화·따뜻한울림 버프를 지우던 버그.
                //   스탯 버프를 가진 효과와 지속회복(재생)은 해제 대상 아님.
                bool isDebuff = e.IsStatDebuff
                    || (e.IsStatusEffect && !e.IsStatBuff && e.StatusType != StatusEffectType.Regeneration);
                if (isDebuff) { _effects.RemoveAt(i); removed++; }
            }
            return removed;
        }

        /// <summary>지속 턴이 있는 효과(턴제 버프·디버프·상태이상)를 전부 제거. 제거한 효과 목록 반환.
        ///   부활하면 부여돼 있던 버프는 유지되지 않고, 디버프·상태이상도 같이 풀린다(2026-11-24 유저 확인).
        ///   상시 효과(패시브·펫 상시)는 건드리지 않는다.</summary>
        public List<BattleEffect> RemoveAllTimed()
        {
            var removed = _effects.Where(e => !e.IsPermanent).ToList();
            foreach (var e in removed) _effects.Remove(e);
            return removed;
        }

        /// <summary>만료된 효과 제거</summary>
        public void RemoveExpired()
        {
            _effects.RemoveAll(e => e.IsExpired);
        }

        #region 버프 집계 (StatCalculator 호환)

        /// <summary>
        /// 분리된 버프 반환: (상시, 턴제, 펫)
        /// StatCalculator.Calculate()의 PartyPermanentBuffs/PartyTimedBuffs/PartyPetBuffs에 대응
        /// 게임 룰: 한 묶음(상시/턴제/펫) 안의 모든 효과를 통합해 같은 BuffSet 필드끼리 MaxMerge.
        /// 자버프/파티버프, 패시브/스킬을 더 잘게 쪼개지 않는다 — 그렇게 하면 카테고리 간 Add가 끼어 룰을 깬다.
        /// </summary>
        public (BuffSet Permanent, BuffSet Timed, BuffSet Pet) GetSeparatedBuffs()
        {
            // 상시 = (PassiveSelf, PassiveParty) 한 묶음으로 통합 MaxMerge
            var permanent = AggregateBuffsByCategories(
                EffectCategory.PassiveSelfBuff,
                EffectCategory.PassivePartyBuff);

            // 턴제 = (ConditionalSelf, ConditionalParty, ActiveSelf, ActiveParty) 한 묶음으로 통합 MaxMerge
            var timed = AggregateBuffsByCategories(
                EffectCategory.ConditionalSelfBuff,
                EffectCategory.ConditionalPartyBuff,
                EffectCategory.ActiveSelfBuff,
                EffectCategory.ActivePartyBuff);

            // 펫 = PetBuff (별개 카테고리, 같은 묶음 내에서는 동일 룰 적용)
            var pet = AggregateBuffsByCategories(EffectCategory.PetBuff);

            return (permanent, timed, pet);
        }

        /// <summary>
        /// 전체 버프 합산 (상시 + 턴제 + 펫)
        /// </summary>
        public BuffSet GetTotalBuffs()
        {
            var (permanent, timed, pet) = GetSeparatedBuffs();
            var total = new BuffSet();
            total.Add(permanent);
            total.Add(timed);
            total.Add(pet);
            // 중첩형 = StackBuff (공성 시뮬 런타임 중첩 — 쥬다스 물공 중첩). 상시·턴제와 별개 묶음.
            total.Add(AggregateBuffsByCategories(EffectCategory.StackBuff));
            return total;
        }

        /// <summary>
        /// 지정한 카테고리들의 버프를 한 묶음으로 보고 통합 MaxMerge.
        /// 같은 BuffSet 필드(같은 종류)면 가장 높은 값만 살아남는다.
        /// </summary>
        private BuffSet AggregateBuffsByCategories(params EffectCategory[] categories)
        {
            var total = new BuffSet();
            foreach (var category in categories)
            {
                foreach (var effect in _effects.Where(e =>
                    e.Category == category && e.IsStatBuff && !e.IsExpired))
                {
                    total.MaxMerge(effect.BuffValues);
                }
            }
            return total;
        }

        #endregion

        #region 디버프 집계 (DamageCalculator 호환)

        /// <summary>
        /// 전체 디버프 합산
        /// 게임 룰: (상시, 턴제, 펫) 3카테고리 — 카테고리 내 통합 MaxMerge, 카테고리 간 Add.
        /// </summary>
        public DebuffSet GetTotalDebuffs()
        {
            // 상시 = PassiveDebuff
            var permanent = AggregateDebuffsByCategories(EffectCategory.PassiveDebuff);

            // 턴제 = ConditionalDebuff + ActiveDebuff 한 묶음으로 통합 MaxMerge
            var timed = AggregateDebuffsByCategories(
                EffectCategory.ConditionalDebuff,
                EffectCategory.ActiveDebuff);

            // 펫 = PetDebuff (별개 카테고리)
            var pet = AggregateDebuffsByCategories(EffectCategory.PetDebuff);

            // 중첩형 = StackDebuff (타수마다 쌓이는 디버프 — 상시·턴제와 별개, 아일린 방깎 중첩)
            var stacked = AggregateDebuffsByCategories(EffectCategory.StackDebuff);

            var total = new DebuffSet();
            total.Add(permanent);
            total.Add(timed);
            total.Add(pet);
            total.Add(stacked);
            return total;
        }

        /// <summary>
        /// 지정한 카테고리들의 디버프를 한 묶음으로 보고 통합 MaxMerge(버프와 동일 규칙).
        /// 게임 룰: 같은 종류·같은 타입(상시/턴제)의 디버프는 **가장 높은 값만 적용**.
        ///   예) 풍연 방깎24[턴제] + 레이첼 방깎36[턴제] = 36 (합산 60 아님).
        /// 카테고리 간(상시 vs 턴제)은 GetTotalDebuffs에서 Add — 비스킷 방깎20[상시] + 레이첼 방깎36[턴제] = 56은 그대로.
        ///   (타카 EagleClaw 취약은 PassiveDebuff=상시라 레이첼 턴제와 다른 카테고리 → Add 유지.)
        /// 같은 출처 재적용은 AddEnemyDebuff의 RemoveBySource로 1회만 유지.
        /// </summary>
        private DebuffSet AggregateDebuffsByCategories(params EffectCategory[] categories)
        {
            var total = new DebuffSet();
            foreach (var category in categories)
            {
                foreach (var effect in _effects.Where(e =>
                    e.Category == category && e.IsStatDebuff && !e.IsExpired))
                {
                    total.MaxMerge(effect.DebuffValues);
                }
            }
            return total;
        }

        #endregion

        #region 상태이상 조회

        /// <summary>
        /// 활성 상태이상 효과 목록
        /// </summary>
        public List<BattleEffect> GetActiveStatusEffects()
        {
            return _effects
                .Where(e => e.IsStatusEffect && !e.IsExpired)
                .ToList();
        }

        /// <summary>
        /// 특정 상태이상 타입의 활성 효과 조회
        /// </summary>
        public List<BattleEffect> GetStatusEffectsOfType(StatusEffectType type)
        {
            return _effects
                .Where(e => e.StatusType == type && !e.IsExpired)
                .ToList();
        }

        /// <summary>
        /// 특정 상태이상의 총 스택 수
        /// </summary>
        public int GetTotalStacks(StatusEffectType type)
        {
            return _effects
                .Where(e => e.StatusType == type && !e.IsExpired)
                .Sum(e => e.Stacks);
        }

        /// <summary>
        /// 게임 표기 기준 활성 디버프 개수
        /// = 합산 디버프셋의 활성 필드 수 + 활성 상태이상 종류 수
        /// (스택은 1개로 카운트, 같은 종류의 여러 인스턴스도 1개)
        /// </summary>
        public int GetActiveDebuffCount()
        {
            int count = 0;
            var debuffs = GetTotalDebuffs();
            if (debuffs.Def_Reduction > 0) count++;
            if (debuffs.Atk_Reduction > 0) count++;
            if (debuffs.Spd_Reduction > 0) count++;
            if (debuffs.Dmg_Reduction > 0) count++;
            if (debuffs.Cri_Dmg_Reduction > 0) count++;
            if (debuffs.Heal_Reduction > 0) count++;
            if (debuffs.Unrecover > 0) count++;
            if (debuffs.Eff_Red > 0) count++;
            if (debuffs.Eff_Hit_Red > 0) count++;
            if (debuffs.Blk_Red > 0) count++;
            if (debuffs.Dmg_Taken_Increase > 0) count++;
            if (debuffs.Phys_Dmg_Taken_Increase > 0) count++;
            if (debuffs.Mag_Dmg_Taken_Increase > 0) count++;
            if (debuffs.Vulnerability > 0) count++;
            if (debuffs.Boss_Vulnerability > 0) count++;

            count += _effects
                .Where(e => e.IsStatusEffect && !e.IsExpired && e.StatusType.HasValue)
                .Select(e => e.StatusType.Value)
                .Distinct()
                .Count();

            return count;
        }

        #endregion

        #region 턴 관리 (배틀 시뮬레이터용)

        /// <summary>
        /// 턴 경과: 모든 비영구 효과의 남은 턴 1 감소, 만료 효과 제거
        /// </summary>
        public void TickTurn()
        {
            foreach (var effect in _effects)
                effect.TickTurn();
            RemoveExpired();
        }

        #endregion

        #region 조회

        /// <summary>모든 활성 효과</summary>
        public IReadOnlyList<BattleEffect> GetAllEffects() => _effects.AsReadOnly();

        /// <summary>특정 카테고리의 활성 효과</summary>
        public List<BattleEffect> GetEffectsByCategory(EffectCategory category)
        {
            return _effects.Where(e => e.Category == category && !e.IsExpired).ToList();
        }

        /// <summary>CC 효과가 있는지 (행동 불가)</summary>
        public bool HasActionBlockingCC()
        {
            return _effects.Any(e =>
                e.IsStatusEffect && !e.IsExpired
                && e.StatusData != null && e.StatusData.BlocksAction);
        }

        /// <summary>액티브 스킬을 쓸 수 없는 상태인지 — 행동 불가 CC 또는 침묵(액티브 스킬 사용 불가).
        ///   침묵 중에도 기본 공격·패시브 발동은 한다(스킬턴 시전만 막힘).</summary>
        public bool HasSkillBlockingCC()
        {
            return _effects.Any(e =>
                e.IsStatusEffect && !e.IsExpired
                && e.StatusData != null && (e.StatusData.BlocksAction || e.StatusData.BlocksActiveSkill));
        }

        #endregion
    }
}
