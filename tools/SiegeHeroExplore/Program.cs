using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
using GameDamageCalculator.Database;
using GameDamageCalculator.Models;
using GameDamageCalculator.Models.Effects;
using GameDamageCalculator.Services.BattleEngine;

// ============================================================================
// 공성 영웅 DB 탐색 (12초월·잠재3·윈디 — SiegeBatchAllDays 고스펙 프로필과 동일 스펙).
//   전수 조합(125C5 ≈ 2.3억)은 불가 → 단계형:
//   [A] 기준 팀(results/siege/siege_{요일}_12초월_윈디.json의 팀) 기어를 1회 잡고,
//       한 자리씩 DB 전 영웅으로 교체 → 교체 영웅만 기어 탐색 + 짧은 빔(진형·후열은 기준 고정) = 스크리닝 점수.
//   [A3] 메인딜러가 바뀌는 교체(상위 `연결=K`명, 기본 2)는 그 딜러를 넣은 채로 나머지 자리를 전 영웅으로 다시 거른다(타입 연결).
//       물리 취약·물리 공격력·물리 피해 증가처럼 타입별 버프·디버프가 있어 지원 영웅의 가치는 메인딜러의 공격 타입에 달려 있다
//       (2026-12-01 유저). [A1]은 기준 팀 메인딜러 옆에서만 재므로 기준이 마법 딜러면 물리 취약 영웅(일요일 헤브니아)이 잘렸다.
//   [B] 상위 교체들을 서로 다른 자리끼리 2명 교체로 조합해 같은 방식으로 재평가.
//   [C] 상위 팀만 배치와 같은 정식 탐색(전원 기어·진형·자리·빔·좌표상승) — "정식N" 인자로 개수 지정.
//   각성 보유 영웅은 각성 상태(IsAwakened)로 평가 (고스펙 가정).
//   후보 필터(기본 OFF, "필터" 인자로 켬): 요일 감쇄 90%↑ 공격 속성의 딜러 타입(공격형·마법형·만능형)은 후보에서 제외.
//     2026-11-27 기본을 끔 — 목요일(마법 감쇄) 정답인 아일린(만능형·마법)이 이 필터에 잘렸다. 감쇄 속성 딜러도 디버프로 기여한다.
//     단 그 요일 적 상태이상의 파티 면역 보유자(월 지크·수 라이언 등)는 유지. 지원형·방어형은 딜이 본업이 아니라 유지(목~토 비스킷).
//   기준=a,b,c,d,e — 기준 팀을 저장된 공식 결과 대신 직접 지정(교체 탐색은 기준 팀 주변만 보므로, 기준을 바꿔 다른 이웃을 본다).
//     결과 파일은 explore_..._기준-a-b-c-d-e.txt 로 따로 저장.
// 사용: dotnet run -c Release -- 화요일 [limitN] [정식N] [전체] [각성기끔] [기준=a,b,c,d,e] [연결=K]
// ============================================================================
Console.OutputEncoding = Encoding.UTF8;
string day = args.FirstOrDefault(a => a.EndsWith("요일")) ?? "화요일";
int limit = int.TryParse(args.FirstOrDefault(a => a.StartsWith("limit"))?.Substring(5), out var lv) ? lv : int.MaxValue;
int fullN = int.TryParse(args.FirstOrDefault(a => a.StartsWith("정식"))?.Substring(2), out var fv) ? fv : 3;
const int TRANS = 12, POT = 3;

string repoRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
string resDir = System.IO.Path.Combine(repoRoot, "results", "siege");
string basePath = System.IO.Path.Combine(resDir, $"siege_{day}_12초월_윈디.json");
var stage = EnemyDb.SiegeStages[day];
// [각성기끔] 각성기(SkillType.Awaken)를 전 영웅에서 뺀다 — 각성 게이지가 미모델이라 시뮬은 각성기를 쿨 0·비용 0으로
//   스킬 턴마다 쓸 수 있다(쥬다스 「심판의 날」 연속 시전으로 팀 점수의 70%+). 게이지 모델 전까지의 하한 평가용.
bool noAwkSkill = args.Contains("각성기끔");
if (noAwkSkill)
    foreach (var c in CharacterDb.Characters) c.Skills?.RemoveAll(s => s.SkillType == SkillType.Awaken || s.IsTransformOnly);   // 변신 전용 스킬(델론즈)도 게이지가 차야 쓰므로 함께 뺀다

BattleCharacter Hero(int id)
{
    var c = CharacterDb.Characters.First(x => x.Id == id);
    c.ExclusiveWeapon = null;
    return new BattleCharacter
    {
        Character = c, IsSkillEnhanced = true, TranscendLevel = TRANS, IsAwakened = c.HasAwakening,
        PotentialAtkLevel = POT, PotentialDefLevel = POT, PotentialHpLevel = POT, Equipment = null,
    };
}

// 스크리닝용 — 전용무기를 null 거치지 않고 바로 범용 장착(같은 영웅을 여러 병렬 평가가 공유하므로 null 순간이 생기면 경합)
BattleCharacter HeroS(int id)
{
    var c = CharacterDb.Characters.First(x => x.Id == id);
    c.ExclusiveWeapon = ExclusiveWeaponDb.Universal(magic: c.AttackType == AttackType.Magic);
    return new BattleCharacter
    {
        Character = c, IsSkillEnhanced = true, TranscendLevel = TRANS, IsAwakened = c.HasAwakening,
        PotentialAtkLevel = POT, PotentialDefLevel = POT, PotentialHpLevel = POT, Equipment = null,
    };
}

SiegeOptimizerConfig Cfg(List<BattleCharacter> team, bool full, string formation = null, List<string> back = null, bool beam = true, int width = 4)
{
    var cfg = new SiegeOptimizerConfig
    {
        FixedMembers = team, Candidates = new List<BattleCharacter>(), PartySize = 5, SiegeStage = stage,
        AllyPet = PetDb.GetByName("윈디"), PetStar = 6, PetEnhance = 3, PetOptionAtkRate = 72, MaxTurns = 70,
        AutoEquip = true, SearchExclusiveWeapon = true, FloorFirstGear = true, AllyDeathPenalty = 0,   // 사망은 고정 감점 없이 점수로만 (2026-12-01 유저)
        OptimizeRotation = true,
    };
    if (full)
    {
        // SiegeBatchAllDays 12초월 기본과 동일 (진형·자리 전체 탐색, 좌표상승, 권능반지)
        cfg.EnableSurvivalRings = true; cfg.RotationBeamWidth = 10; cfg.RotationMaxDepth = 36; cfg.CoordinateAscentGear = true;
        cfg.CounterattackSearchSeeds = day == "금요일" ? 10 : day == "일요일" ? 4 : 1;
        // 정식 탐색은 전 요일 추첨 16판 평균으로 평가(SiegeBuildSearch와 같은 기준 — 일요일 2026-12-08, 나머지 2026-12-09 유저 승인).
        //   `표본평가끔` = 예전 기준(일요일만 16시드 기댓값, 그 외 적 난수 1판).
        bool sampledEval = !args.Contains("표본평가끔");
        cfg.EvalSeeds = sampledEval || day == "일요일" ? 16 : 1;
        cfg.EvalSampled = sampledEval;
    }
    else
    {
        // 스크리닝: 진형·후열 고정, 좁은 빔, 프록시 기어(QuickGear), 전용은 범용 장착(조율 탐색 생략), 반지·좌표상승 없음
        cfg.EnableSurvivalRings = false; cfg.RotationBeamWidth = width; cfg.RotationMaxDepth = 28;
        cfg.QuickGear = true; cfg.SearchExclusiveWeapon = false;
        cfg.OptimizeRotation = beam;   // false = 자동 로테 점수만 (1차 거름용)
        foreach (var b in team.Where(b => b.Equipment == null && b.Character.ExclusiveWeapon == null))
            b.Character.ExclusiveWeapon = ExclusiveWeaponDb.Universal(magic: b.Character.AttackType == AttackType.Magic);
        cfg.ForcedFormation = formation; cfg.ForcedBackRow = back;
    }
    return cfg;
}

// ---- 기준 팀
int[] baseIds; string jForm; List<string> jBack;
using (var doc = JsonDocument.Parse(System.IO.File.ReadAllText(basePath)))
{
    baseIds = doc.RootElement.GetProperty("team").EnumerateArray().Select(t => t.GetProperty("id").GetInt32()).ToArray();
    jForm = doc.RootElement.GetProperty("formation").GetString();
    jBack = doc.RootElement.GetProperty("backRow").EnumerateArray().Select(x => x.GetString()).ToList();
}
// 기준= : 기준 팀 직접 지정 (진형·후열은 정식 탐색이 다시 잡는다 — quickbase와 같이 쓰면 저장된 결과의 진형·후열이 그대로 쓰이므로 금지)
string[] baseNames = args.FirstOrDefault(a => a.StartsWith("기준="))?.Substring(3).Split(',', StringSplitOptions.RemoveEmptyEntries);
if (baseNames != null)
{
    if (baseNames.Length != 5 || args.Contains("quickbase")) { Console.WriteLine("기준= 은 영웅 5명, quickbase 없이"); return; }
    baseIds = baseNames.Select(n => CharacterDb.Characters.First(c => c.Name == n).Id).ToArray();
}
var sw = Stopwatch.StartNew();
var baseTeam = baseIds.Select(Hero).ToList();
// quickbase(측정용): 기준 팀도 저예산(기존 결과의 진형·후열 고정)으로 — 정식은 20분+ 소요
var baseRes = new SiegeOptimizer().Optimize(args.Contains("quickbase") ? Cfg(baseTeam, full: false, jForm, jBack) : Cfg(baseTeam, full: true));
string baseForm = baseRes.BestFormation;
var baseBack = baseRes.BestBackRow.ToList();
var baseParty = baseRes.BestParty;   // 기어 장착된 객체 (이후 교체 평가에서 재사용)
var log = new StringBuilder();
void Out(string s) { lock (log) { Console.WriteLine(s); log.AppendLine(s); } }
Out($"═══ {day} 영웅 DB 탐색 (12초월·잠재3·윈디, 각성 보유 영웅은 각성{(noAwkSkill ? " · 각성기 끔" : "")}) ═══");
Out($"[기준·정식] {string.Join(",", baseParty.Select(b => b.Character.Name))} = {baseRes.BestScore:N0} ({baseForm}, 후열 {string.Join(",", baseBack)}) — {sw.Elapsed.TotalMinutes:F1}분");

// 평가마다 BattleCharacter 얕은 복제 — 옵티마이저가 IsBackPosition 등을 바꾸므로 병렬 평가 간 공유 금지.
//   Equipment(기어 객체)는 기준 멤버가 이미 장착 → 읽기만 함(QuickGear·전용 탐색 OFF라 기준 멤버 변경 없음).
static BattleCharacter Clone(BattleCharacter b)
{
    var c = new BattleCharacter();
    foreach (var pi in typeof(BattleCharacter).GetProperties())
        if (pi.CanRead && pi.CanWrite) pi.SetValue(c, pi.GetValue(b));
    return c;
}
var po = new ParallelOptions { MaxDegreeOfParallelism = 10 };

// 스크리닝 기준점: 같은 저예산 파이프라인으로 기준 팀 재평가(공정 비교)
//   free = 진형·후열을 고정하지 않고 스크리닝이 스스로 고른다(밸런스·보호 × 후열 배치). 교체 영웅이 들어오면 최적 진형이
//   달라질 수 있어(토요일: 타카→아일린이면 밸런스 후열 2명 → 보호 진형 라이언 단독 후열) [A2]·[B]는 free로 잰다.
//   [A1] 자동로테 1차 거름만 기준 진형·후열 고정(건수가 많아서).
double Screen(List<BattleCharacter> team, List<string> back, out SiegeOptimizerResult r, bool beam = true, bool free = false, int width = 4)
{
    r = new SiegeOptimizer().Optimize(Cfg(team, full: false, free ? null : baseForm, free ? null : back, beam, width));
    return r.BestScore;
}
string Seat(SiegeOptimizerResult r) => r == null ? "" : $"{r.BestFormation?.Replace(" 진형", "")}·후열 {string.Join("+", r.BestBackRow ?? new List<string>())}";
var t0 = Stopwatch.StartNew();
double baseScreen = Screen(baseParty.Select(Clone).ToList(), baseBack, out var baseScreenRes, free: true);
Out($"[기준·스크리닝] {baseScreen:N0} ({Seat(baseScreenRes)}) ({t0.Elapsed.TotalSeconds:F0}s)");

// ---- [A] 1자리 교체
var inTeam = new HashSet<int>(baseIds);
// 후보 필터: 요일 감쇄 속성 딜러 제외 (그 요일 상태이상 파티 면역 보유자는 유지)
var dayStatuses = new HashSet<StatusEffectType>();
double physRed = 0, magRed = 0;
foreach (var w in stage.Waves)
    foreach (var se in w.Enemies)
    {
        var en = EnemyDb.AllEnemies.FirstOrDefault(e => e.Id == se.EnemyId);
        if (en == null) continue;
        physRed = Math.Max(physRed, en.PhysicalReduction); magRed = Math.Max(magRed, en.MagicReduction);
        foreach (var sk in en.Skills ?? new())
            foreach (var st in sk.GetLevelData(false)?.StatusEffects ?? new())
                dayStatuses.Add(st.Type);
    }
AttackType? reducedType = physRed >= 90 ? AttackType.Physical : magRed >= 90 ? AttackType.Magic : (AttackType?)null;
bool GrantsDayImmunity(Character c)
{
    if (c.Passive == null) return false;
    var effs = c.Passive.LevelData.Values.SelectMany(l => l.Effects ?? new())
        .Concat((c.Passive.TranscendBonuses ?? new()).Values.SelectMany(t => t.Effects ?? new()));
    return effs.Any(e => e.Type == PersistentEffectType.Immunity && e.Target == EffectTarget.Party
        && e.StatusImmunity?.Types != null && e.StatusImmunity.Types.Any(dayStatuses.Contains));
}
var dealerTypes = new HashSet<string> { "공격형", "마법형", "만능형" };
bool filterOn = args.Contains("필터") && reducedType != null;
var others = CharacterDb.Characters.Where(c => !inTeam.Contains(c.Id)).ToList();
var kept = others.Where(c => !filterOn || c.AttackType != reducedType || !dealerTypes.Contains(c.Type) || GrantsDayImmunity(c)).ToList();
// 후보=a,b,c : 후보를 이름으로 한정(진단용 — 특정 영웅이 각 단계에서 몇 점인지 빠르게 볼 때).
var onlyNames = args.FirstOrDefault(a => a.StartsWith("후보="))?.Substring(3).Split(',', StringSplitOptions.RemoveEmptyEntries);
if (onlyNames != null) kept = kept.Where(c => onlyNames.Contains(c.Name)).ToList();
var pool = kept.Select(c => c.Id).ToList();
if (filterOn)
{
    var exempt = others.Where(c => c.AttackType == reducedType && dealerTypes.Contains(c.Type) && GrantsDayImmunity(c)).Select(c => c.Name).ToList();
    Out($"[후보 필터] {(reducedType == AttackType.Physical ? "물리" : "마법")} 감쇄 90% 요일 — 해당 속성 딜러 {others.Count - kept.Count}명 제외, 후보 {kept.Count}명"
        + $" (적 상태이상 {string.Join("·", dayStatuses)} 면역이라 유지: {(exempt.Count > 0 ? string.Join(", ", exempt) : "없음")})");
}
else Out($"[후보 필터] 없음 — 후보 {kept.Count}명");
// [A1] 전 영웅 × 전 자리 — 자동 로테 점수(빔 없음)로 1차 거름. [A2] 자리별 상위 TOP_AUTO명만 짧은 빔으로 재평가.
//   빔상위=N : 자리별로 [A2]에 올리는 인원(기본 12). 자동만 : [A1] 전체 순위만 찍고 끝(1차 거름이 누굴 자르는지 진단용).
int TOP_AUTO = int.TryParse(args.FirstOrDefault(a => a.StartsWith("빔상위="))?.Substring(4), out var tav) ? tav : 12;

// 거름빔=W : [A1] 1차 거름을 자동 로테 대신 폭 W짜리 좁은 빔(진형·후열 고정)으로 잰다.
//   자동 로테 점수는 디버프·버프로 기여하는 영웅을 못 가린다(목요일 타카 자리 아일린: 자동 81위/121, 정밀 탐색은 기준 +20%).
//   기본 폭 1. 거름빔=0 이면 예전 방식(자동 로테 점수).
int a1Width = int.TryParse(args.FirstOrDefault(a => a.StartsWith("거름빔="))?.Substring(4), out var a1w) ? a1w : 1;
double A1Score(List<BattleCharacter> team, List<string> back) => a1Width > 0 ? Screen(team, back, out _, width: a1Width) : Screen(team, back, out _, beam: false);
double baseAuto = A1Score(baseParty.Select(Clone).ToList(), baseBack);
Out($"[기준·{(a1Width > 0 ? $"거름빔 폭{a1Width}" : "자동로테")}] {baseAuto:N0}");
var autoBag = new System.Collections.Concurrent.ConcurrentBag<(int Slot, int HeroId, string Name, double Score)>();
int done = 0;
var ta = Stopwatch.StartNew();
var jobs = Enumerable.Range(0, baseParty.Count).SelectMany(slot => pool.Select(hid => (slot, hid))).Take(limit).ToList();
List<BattleCharacter> SwapTeam(int slot, int hid, out List<string> back)
{
    var team = baseParty.Select(Clone).ToList();
    var nh = HeroS(hid);
    team[slot] = nh;
    back = baseBack.Select(n => n == baseParty[slot].Character.Name ? nh.Character.Name : n).ToList();
    return team;
}
Parallel.ForEach(jobs, po, job =>
{
    var (slot, hid) = job;
    var team = SwapTeam(slot, hid, out var back);
    try { autoBag.Add((slot, hid, team[slot].Character.Name, A1Score(team, back))); }
    catch (Exception ex) { lock (log) Out($"  [오류] {team[slot].Character.Name}: {ex.Message}"); }
    int d = System.Threading.Interlocked.Increment(ref done);
    if (d % 50 == 0) Console.WriteLine($"  … 자동 {d}/{jobs.Count}건 ({ta.Elapsed.TotalMinutes:F1}분)");
});
Out($"\n[A1] 1차 거름({(a1Width > 0 ? $"빔 폭{a1Width}" : "자동로테")}) {autoBag.Count}건 — {ta.Elapsed.TotalMinutes:F1}분");
for (int slot = 0; slot < baseParty.Count; slot++)
    Out($"  {baseParty[slot].Character.Name} 자리 1차 상위: " + string.Join(" / ", autoBag.Where(x => x.Slot == slot)
        .OrderByDescending(x => x.Score).Take(TOP_AUTO).Select(x => $"{x.Name} {x.Score / baseAuto * 100:F0}%")));
// 전체 순위(파일에만) — 1차 거름에서 잘린 영웅이 몇 위였는지 나중에 확인할 수 있게.
for (int slot = 0; slot < baseParty.Count; slot++)
    lock (log) log.AppendLine($"  [A1 전체] {baseParty[slot].Character.Name} 자리: " + string.Join(" / ", autoBag.Where(x => x.Slot == slot)
        .OrderByDescending(x => x.Score).Select((x, i) => $"{i + 1}.{x.Name} {x.Score / baseAuto * 100:F0}%")));
if (args.Contains("자동만")) { Save(); return; }
var beamJobs = Enumerable.Range(0, baseParty.Count)
    .SelectMany(slot => autoBag.Where(x => x.Slot == slot).OrderByDescending(x => x.Score).Take(TOP_AUTO)).ToList();
var single = new System.Collections.Concurrent.ConcurrentBag<(int Slot, int HeroId, string Name, double Score, string Seat)>();
// 교체별 스크리닝 결과의 메인딜러(딜 1위)·진형·후열 — [A3]가 쓴다.
var a2Info = new System.Collections.Concurrent.ConcurrentDictionary<(int Slot, int HeroId), (string Top, string Form, List<string> Back)>();
done = 0; ta.Restart();
Parallel.ForEach(beamJobs, po, job =>
{
    var team = SwapTeam(job.Slot, job.HeroId, out var back);
    try
    {
        double sc = Screen(team, back, out var sr, free: true); single.Add((job.Slot, job.HeroId, job.Name, sc, Seat(sr)));
        a2Info[(job.Slot, job.HeroId)] = (sr.BestResult?.CharacterResults.OrderByDescending(c => c.TotalDamage).FirstOrDefault()?.CharacterName,
            sr.BestFormation, (sr.BestBackRow ?? new List<string>()).ToList());
    }
    catch (Exception ex) { lock (log) Out($"  [오류] {job.Name}: {ex.Message}"); }
    int d = System.Threading.Interlocked.Increment(ref done);
    if (d % 10 == 0) Console.WriteLine($"  … 빔 {d}/{beamJobs.Count}건 ({ta.Elapsed.TotalMinutes:F1}분)");
});
Out($"\n[A2] 1자리 교체 빔 재평가 {single.Count}건 — {ta.Elapsed.TotalMinutes:F1}분 (건당 {ta.Elapsed.TotalSeconds / Math.Max(1, single.Count):F1}s)");
for (int slot = 0; slot < baseParty.Count; slot++)
{
    var top = single.Where(x => x.Slot == slot).OrderByDescending(x => x.Score).Take(6).ToList();
    Out($"  {baseParty[slot].Character.Name} 자리: " + string.Join(" / ", top.Select(x => $"{x.Name} {x.Score / baseScreen * 100:F1}%")));
}
var improving = single.Where(x => x.Score > baseScreen).OrderByDescending(x => x.Score).ToList();
Out($"  기준 초과 교체 {improving.Count}건: " + string.Join(", ", improving.Take(15).Select(x => $"{baseParty[x.Slot].Character.Name}→{x.Name} {x.Score:N0} [{x.Seat}]")));
if (limit != int.MaxValue) { Save(); return; }

// ---- [A3] 메인딜러가 바뀌는 교체: 그 딜러를 넣은 채로 나머지 자리를 다시 거른다 (타입 연결 — 머리말 참조)
int linkK = int.TryParse(args.FirstOrDefault(a => a.StartsWith("연결="))?.Substring(3), out var lkv) ? lkv : 2;
string baseMain = baseScreenRes.BestResult?.CharacterResults.OrderByDescending(c => c.TotalDamage).FirstOrDefault()?.CharacterName;
var linked = new System.Collections.Concurrent.ConcurrentBag<(List<int> Ids, double Score, string Seat)>();
var newMains = single.Where(x => a2Info.TryGetValue((x.Slot, x.HeroId), out var inf0) && inf0.Top == x.Name && x.Name != baseMain && x.Score > baseScreen * 0.9)
    .OrderByDescending(x => x.Score).GroupBy(x => x.HeroId).Select(g => g.First()).Take(linkK).ToList();
Out($"\n[A3] 기준 메인딜러 {baseMain} · 메인딜러가 바뀌는 교체 {newMains.Count}건: {string.Join(", ", newMains.Select(x => $"{baseParty[x.Slot].Character.Name}→{x.Name}"))}");
foreach (var nm in newMains)
{
    var inf = a2Info[(nm.Slot, nm.HeroId)];
    var tl = Stopwatch.StartNew();
    List<BattleCharacter> TeamD(int slot2, int hid2, out List<string> back)
    {
        var team = baseParty.Select(Clone).ToList();
        team[nm.Slot] = HeroS(nm.HeroId);
        back = inf.Back.ToList();
        if (slot2 >= 0)
        {
            var h = HeroS(hid2);
            string old = team[slot2].Character.Name;
            team[slot2] = h;
            back = back.Select(n => n == old ? h.Character.Name : n).ToList();
        }
        return team;
    }
    double ScreenAt(List<BattleCharacter> team, List<string> back)
        => new SiegeOptimizer().Optimize(Cfg(team, full: false, inf.Form, back, true, Math.Max(1, a1Width))).BestScore;
    double refD = ScreenAt(TeamD(-1, 0, out var backD), backD);
    var bagD = new System.Collections.Concurrent.ConcurrentBag<(int Slot, int HeroId, string Name, double Score)>();
    var jobsD = Enumerable.Range(0, baseParty.Count).Where(sl => sl != nm.Slot)
        .SelectMany(sl => pool.Where(h => h != nm.HeroId).Select(h => (Slot: sl, HeroId: h))).ToList();
    int doneD = 0;
    Parallel.ForEach(jobsD, po, job =>
    {
        var team = TeamD(job.Slot, job.HeroId, out var back);
        try { bagD.Add((job.Slot, job.HeroId, team[job.Slot].Character.Name, ScreenAt(team, back))); }
        catch (Exception ex) { lock (log) Out($"  [오류] {nm.Name}+{team[job.Slot].Character.Name}: {ex.Message}"); }
        int d = System.Threading.Interlocked.Increment(ref doneD);
        if (d % 50 == 0) Console.WriteLine($"  … {nm.Name} 재거름 {d}/{jobsD.Count}건 ({tl.Elapsed.TotalMinutes:F1}분)");
    });
    Out($"  ▷ {nm.Name}({baseParty[nm.Slot].Character.Name} 자리, {inf.Form} 후열 {string.Join("+", inf.Back)}) 넣고 재거름 {bagD.Count}건 — {nm.Name} 팀 거름 점수 {refD:N0} · {tl.Elapsed.TotalMinutes:F1}분");
    foreach (int sl in Enumerable.Range(0, baseParty.Count).Where(sl => sl != nm.Slot))
    {
        Out($"    {baseParty[sl].Character.Name} 자리 상위: " + string.Join(" / ", bagD.Where(x => x.Slot == sl).OrderByDescending(x => x.Score).Take(8).Select(x => $"{x.Name} {x.Score / refD * 100:F0}%")));
        lock (log) log.AppendLine($"    [A3 전체] {nm.Name} 팀 · {baseParty[sl].Character.Name} 자리: " + string.Join(" / ", bagD.Where(x => x.Slot == sl)
            .OrderByDescending(x => x.Score).Select((x, i) => $"{i + 1}.{x.Name} {x.Score / refD * 100:F0}%")));
    }
    // 그 딜러 팀의 거름 점수를 넘는 교체(자리별 상위 3)를 [A2]와 같은 빔(진형·후열 자유)으로 재평가 → [C] 후보에 합류
    var promo = Enumerable.Range(0, baseParty.Count).Where(sl => sl != nm.Slot)
        .SelectMany(sl => bagD.Where(x => x.Slot == sl && x.Score > refD).OrderByDescending(x => x.Score).Take(3)).ToList();
    var mine = new System.Collections.Concurrent.ConcurrentBag<(string Desc, double Score, string Seat)>();
    Parallel.ForEach(promo, po, pm =>
    {
        var team = TeamD(pm.Slot, pm.HeroId, out var back);
        try
        {
            double sc = Screen(team, back, out var sr, free: true);
            linked.Add((team.Select(t => t.Character.Id).ToList(), sc, Seat(sr)));
            mine.Add(($"{baseParty[pm.Slot].Character.Name}→{pm.Name}", sc, Seat(sr)));
        }
        catch (Exception ex) { lock (log) Out($"  [오류] {nm.Name}+{pm.Name}: {ex.Message}"); }
    });
    Out($"    빔 재평가 {mine.Count}건: " + string.Join(", ", mine.OrderByDescending(x => x.Score).Take(8).Select(x => $"{x.Desc} {x.Score:N0}({x.Score / baseScreen * 100:F0}%) [{x.Seat}]")));
}

// ---- [B] 2자리 교체 (서로 다른 자리, 상위 교체끼리)
var topPerSlot = Enumerable.Range(0, baseParty.Count)
    .SelectMany(s => single.Where(x => x.Slot == s && x.Score > baseScreen * 0.97).OrderByDescending(x => x.Score).Take(3)).ToList();
var pairs = new List<(int S1, int H1, int S2, int H2)>();
for (int i = 0; i < topPerSlot.Count; i++)
    for (int j = i + 1; j < topPerSlot.Count; j++)
        if (topPerSlot[i].Slot != topPerSlot[j].Slot && topPerSlot[i].HeroId != topPerSlot[j].HeroId)
            pairs.Add((topPerSlot[i].Slot, topPerSlot[i].HeroId, topPerSlot[j].Slot, topPerSlot[j].HeroId));
var tb = Stopwatch.StartNew();
var doubles = new System.Collections.Concurrent.ConcurrentBag<(List<int> Ids, double Score, string Seat)>();
Parallel.ForEach(pairs, po, pr =>
{
    var (s1, h1, s2, h2) = pr;
    var team = baseParty.Select(Clone).ToList();
    var a = HeroS(h1); var b = HeroS(h2);
    team[s1] = a; team[s2] = b;
    var back = baseBack.Select(n => n == baseParty[s1].Character.Name ? a.Character.Name
                                  : n == baseParty[s2].Character.Name ? b.Character.Name : n).ToList();
    try { double sc = Screen(team, back, out var sr, free: true); doubles.Add((team.Select(t => t.Character.Id).ToList(), sc, Seat(sr))); }
    catch (Exception ex) { lock (log) Out($"  [오류] {a.Character.Name}+{b.Character.Name}: {ex.Message}"); }
});
Out($"\n[B] 2자리 교체 {doubles.Count}건 — {tb.Elapsed.TotalMinutes:F1}분");
foreach (var d in doubles.OrderByDescending(d => d.Score).Take(8))
    Out($"  {string.Join(",", d.Ids.Select(i => CharacterDb.Characters.First(c => c.Id == i).Name))} = {d.Score:N0} ({d.Score / baseScreen * 100:F1}%) [{d.Seat}]");

// ---- [C] 상위 팀 정식 탐색
var cands = single.Select(x => { var ids = baseIds.ToList(); ids[x.Slot] = x.HeroId; return (Ids: ids, x.Score); })
    .Concat(doubles.Select(d => (d.Ids, d.Score)))
    .Concat(linked.Select(d => (d.Ids, d.Score)))
    .OrderByDescending(x => x.Score)   // 기준 초과 필터 없음: 스크리닝은 교체 영웅에 범용 전용·프록시 기어라 불리 → 상위 N팀을 정식으로 재판정
    .GroupBy(x => string.Join(",", x.Ids.OrderBy(i => i))).Select(g => g.First())
    .Take(fullN).ToList();
Out($"\n[C] 정식 탐색 {cands.Count}팀 (기준 정식 {baseRes.BestScore:N0})");
// 정식 탐색은 전용무기 조율이 Character(정적 DB 객체)를 바꾸므로, 같은 영웅이 여러 팀에 있으면 병렬 시 경합.
//   → 영웅이 겹치지 않는 팀끼리만 동시에, 겹치면 순차(간단히: 팀별 순차 실행 대신 겹침 없는 묶음 단위 병렬).
var finalsBag = new System.Collections.Concurrent.ConcurrentBag<(string Team, double Score, SiegeOptimizerResult R, double Min)>();
var remainingC = cands.ToList();
while (remainingC.Count > 0)
{
    var batch = new List<(List<int> Ids, double Score)>(); var used = new HashSet<int>();
    foreach (var c in remainingC.ToList())
        if (!c.Ids.Any(used.Contains)) { batch.Add(c); foreach (var i in c.Ids) used.Add(i); remainingC.Remove(c); }
    Parallel.ForEach(batch, po, c =>
    {
        var tc = Stopwatch.StartNew();
        var team = c.Ids.Select(Hero).ToList();
        var r = new SiegeOptimizer().Optimize(Cfg(team, full: true));
        finalsBag.Add((string.Join(",", r.BestParty.Select(b => b.Character.Name)), r.BestScore, r, tc.Elapsed.TotalMinutes));
    });
}
var finals = finalsBag.OrderByDescending(f => f.Score).ToList();
foreach (var (nm, sc, r, min) in finals)
{
    Out($"  {nm} = {sc:N0} ({sc / baseRes.BestScore * 100:F1}% of 기준) {r.BestFormation} 후열 {string.Join(",", r.BestBackRow)} — {min:F1}분");
    foreach (var cr in r.BestResult?.CharacterResults.OrderByDescending(x => x.TotalDamage) ?? Enumerable.Empty<SiegeCharacterResult>())
        Out($"      {cr.CharacterName}: {cr.TotalDamage:N0} ({cr.DamageShare:F1}%){(cr.Died ? " 사망" : "")}");
}
var best = finals.FirstOrDefault();
if (best.R != null && best.Score > baseRes.BestScore)
{
    Out($"\n★ 최고: {best.Team} = {best.Score:N0} (기준 대비 {(best.Score / baseRes.BestScore - 1) * 100:+0.0;-0.0}%)");
    Out("  기어: "); foreach (var g in best.R.GearLog) Out("    " + g);
}
else Out($"\n★ 기준 팀({baseRes.BestScore:N0})을 넘는 팀 없음");
Out($"총 소요 {sw.Elapsed.TotalMinutes:F1}분");
Save();

void Save()
{
    string outPath = System.IO.Path.Combine(resDir, $"explore_{day}_12초월_윈디{(noAwkSkill ? "_각성기끔" : "")}{(filterOn ? "_필터" : "")}{(args.Contains("자동만") ? "_자동만" : "")}{(onlyNames != null ? "_진단" : "")}{(a1Width == 0 ? "_자동거름" : a1Width != 1 ? $"_거름빔{a1Width}" : "")}{(baseNames != null ? "_기준-" + string.Join("-", baseNames) : "")}.txt");
    System.IO.File.WriteAllText(outPath, log.ToString(), Encoding.UTF8);
    Console.WriteLine($"→ {outPath}");
}
