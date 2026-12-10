using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using GameDamageCalculator.Database;
using GameDamageCalculator.Models;
using GameDamageCalculator.Services.BattleEngine;

// ============================================================================
// 공성 빌드 정밀 탐색 + 저장/불러오기 — 탐색 경로 2종.
//   탐색은 한 번에 1시간 안팎 걸리지만 찾은 빌드는 results/siege/build_*.json 에 구조화해 저장하므로
//   (장비·장신구·전용장비·자리·로테) 다음부터는 "불러오기"로 탐색 없이 재생한다.
//   저장 파일은 "지금까지 찾은 최고 빌드"다 — 다시 탐색해도 현재 엔진으로 재평가한 저장 빌드보다 높을 때만 바뀐다.
//
//   [고점 경로] (기본, `고점=<유저 최고점>`) — 속공 순서·공격력 순위(쿨감·버프 수령자)처럼 템 옵션을 따로 손봐야 하는 수까지
//       전부 탐색한다. 유저 최고점을 넣으면 출발 순서를 바꿔 가며 여러 번 탐색해(출발=N) 그 점수가 어느 단계의 손질로
//       나오는지(정석 → 공격력 순위 → 행동 순서 → 속공 선행 사다리), 더 높은 점수가 있는지를 본다.
//   [정석 경로] (`정석`) — 위 손질 없이 기본 탐색 + 로테 다듬기 + 생존 보강까지만. 따라 하기 쉬운 빌드.
//       고점 탐색의 앞부분이 곧 정석이라, 고점 탐색을 돌리면 정석 빌드도 함께 저장된다(파일 이름에 _정석).
//
// 사용: SiegeBuildSearch <요일> 팀=a,b,c,d,e [고점=13090000 | 정석] [출발=N] [다시] [진형=밸런스 진형] [후열=x,y] [불러오기] [연장끔] [턴로그] [각성기끔] [시도]
//        [6초월] [델로|리첼] [노각성] [dw] [quick] [nospd] [noorder] [nopolish] [nosurv] [noedit] [norank]
//        [페널티N] [반격시드N] [평가시드N]
//   팀 순서 = 첫 탐색의 출발 순서(같은 속공이면 앞에서부터 행동). 저장 키는 팀 구성(순서 무관)이다.
//   출발=N: 출발 순서 N개(입력 순서 → 뒤집은 순서 → 한 칸씩 돌린 순서)로 탐색. 고점=점수를 주면 기본 3, 아니면 1.
//           같은 엔진에서 이미 탐색한 출발 순서는 건너뛴다(`다시`로 강제).
//   수령 자급(고점 경로, 공격력 순위 단계의 일부): 「공격력이 가장 높은 아군」 버프 수령자를 바꿔 볼 때 수령 여부가 바뀌는 영웅의 부옵
//           (치확·약확·치피·공격력%)을 다시 맞춘 뒤에 비교한다. `수령자급끔`으로 끔, `자급최대=N`(다시 맞춰 볼 수령 순서 수, 기본 4).
//           `수령자급` = 저장된 빌드에 이 단계만 다시 돌려 `_자급` 프로필에 저장.
//   부옵 다듬기 — 고점 경로 마지막 단계(SiegeOptimizerConfig.SearchSubPolish): 딜러 부옵을 치확·치피·공격력% 사이에서 한 티어씩 옮겨
//           탐색 점수가 오르고 확인 추첨 평균이 받쳐 주는 이동을 채택. `부옵다듬기끔`으로 끔.
//           `부옵다듬기` = 저장된 빌드에 이 단계만 돌려 `_다듬기` 프로필에 저장.
//   표본 평가·표본 판정(전 요일 기본, 유저 승인 2026-12-09): 탐색 점수 = 추첨 판 16개(적 난수·치명·약점을 판마다 다르게) 평균,
//           저장 빌드 비교 = 추첨 200판 평균. 예전 기준(적 난수 1판·기댓값)은 `표본평가끔 표본판정끔 평가시드1` + `프로필=이름`.
// ============================================================================
Console.OutputEncoding = Encoding.UTF8;
string day = args.FirstOrDefault(a => EnemyDb.SiegeStages.ContainsKey(a));
string teamArg = args.FirstOrDefault(a => a.StartsWith("팀="))?.Substring(2);
if (day == null || teamArg == null)
{
    Console.WriteLine("사용: SiegeBuildSearch <요일> 팀=a,b,c,d,e [고점=<유저 최고점> | 정석] [출발=N] [다시] [진형=밸런스 진형] [후열=x,y] [불러오기] [연장끔] [6초월] [델로|리첼] [노각성] [dw] [quick]");
    return;
}
var teamNames = teamArg.Split(',').Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
var unknown = teamNames.Where(n => !CharacterDb.Characters.Any(c => c.Name == n)).ToList();
if (unknown.Count > 0 || teamNames.Count != 5)
{
    Console.WriteLine($"팀은 DB에 있는 영웅 5명이어야 합니다. (없는 이름: {string.Join(",", unknown)})");
    return;
}

string Val(string key) => args.FirstOrDefault(a => a.StartsWith(key))?.Substring(key.Length);
double? ParseScore(string s)
{
    if (string.IsNullOrWhiteSpace(s)) return null;
    s = s.Replace(",", "").Replace("_", "").Trim();
    double mul = 1;
    if (s.EndsWith("M", StringComparison.OrdinalIgnoreCase)) { mul = 1e6; s = s[..^1]; }
    else if (s.EndsWith("억")) { mul = 1e8; s = s[..^1]; }
    else if (s.EndsWith("만")) { mul = 1e4; s = s[..^1]; }
    return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0 ? v * mul : null;
}
bool quick = args.Contains("quick");
bool noExtend = args.Contains("연장끔");   // [진단] 「공격 N회마다 턴제 버프 +1턴」(쥬리 신의 저울)을 끄고 재생 — 저장 안 함
bool loadOnly = args.Contains("불러오기") || noExtend;
bool turnLog = args.Contains("턴로그");     // [진단] 턴별 행동 로그를 build_*_턴로그.txt 로 따로 저장
bool noAwkSkill = args.Contains("각성기끔"); // 각성 게이지 미모델 → 각성기(쿨 0)를 빼고 탐색(각성기 보유 영웅에겐 하한). 저장 프로필 분리(_각성기끔)
// 불사탐색: [진단] 아군이 죽지 않는다고 놓고 탐색 — 이 편성이 낼 수 있는 순수 딜 천장(생존 제약 없음). 저장 프로필 분리(_불사).
//   유저 최고점이 이 천장보다 높으면 탐색이 아니라 모델(횟수·시간·미모델 효과)이 모자란 것이다.
bool immortalSearch = args.Contains("불사탐색");
// 프로필=이름: 저장 프로필에 꼬리표를 붙여 따로 저장 — 실험용 빌드(예: 불사 빌드를 복사해 필멸 조건으로 손보기)가 정식 저장 빌드를 덮지 않게.
string profTag = args.FirstOrDefault(a => a.StartsWith("프로필="))?.Substring(4);
// 수령=세인>파이: [실험] 「공격력이 가장 높은 아군」 버프(비스킷 장비 강화 등) 수령 순위를 이름으로 고정한 채 탐색·재생한다.
//   "누가 받는 전제로 장비까지 다시 짜면 더 센가"를 재는 용도 — 반드시 `프로필=`과 함께 써서 정식 저장 빌드와 섞이지 않게 한다.
string recvFix = args.FirstOrDefault(a => a.StartsWith("수령="))?.Substring(3);
if (recvFix != null)
{
    if (profTag == null && !args.Contains("불러오기") && !args.Any(a => a.StartsWith("수령비교=") || a.StartsWith("부옵이동=") || a.StartsWith("표본로그=")))
    { Console.WriteLine("수령= 은 프로필=이름 과 함께 써야 합니다(정식 저장 빌드 보호)."); return; }
    SiegeBattleSimulator.DiagForcedBuffOrderNames = recvFix.Split('>', StringSplitOptions.RemoveEmptyEntries).ToList();
}
if (args.Contains("몹보스취약")) SiegeBattleSimulator.DiagBossVulnOnMobs = true;   // [비교] 보스취약을 1·2라운드 몹에도 적용하던 이전 동작
if (noAwkSkill)
    foreach (var c in CharacterDb.Characters) c.Skills?.RemoveAll(s => s.SkillType == SkillType.Awaken || s.IsTransformOnly);   // 변신 전용 스킬(델론즈)도 게이지가 차야 쓰므로 함께 뺀다
if (noExtend)
    foreach (var c in CharacterDb.Characters.Where(c => teamNames.Contains(c.Name) && c.Passive?.LevelData != null))
        foreach (var ld in c.Passive.LevelData.Values) ld.TimedBuffExtendEveryAttacks = 0;
bool lowSpec = args.Contains("6초월");
bool ingame = !args.Contains("dw");
bool awaken = !args.Contains("노각성") && (!lowSpec || args.Contains("각성"));
bool force = args.Contains("다시");
var route = args.Contains("정석") ? SiegeSearchRoute.Standard : SiegeSearchRoute.Peak;
double? targetArg = ParseScore(Val("고점=") ?? Val("목표="));
int TRANS = lowSpec ? 6 : 12, POT = lowSpec ? 0 : 3;
// 펫잠재=66: 펫 잠재 모든 공격력% 합(기본 72 = 18×4). 유저 빌드 대조용.
double PETPOT = double.TryParse(args.FirstOrDefault(a => a.StartsWith("펫잠재="))?.Substring(4), out var pp0) ? pp0 : 72;
string petName = args.Contains("델로") ? "델로" : args.Contains("리첼") ? "리첼" : "윈디";
string formationArg = Val("진형=");
var backArg = Val("후열=")?.Split(',').Select(x => x.Trim()).ToList();
int starts = int.TryParse(Val("출발="), out var sn) && sn > 0 ? sn : (route == SiegeSearchRoute.Peak && targetArg != null ? 3 : 1);
// 사망 페널티 기본 0 (유저 2026-12-01): 사망을 고정 규칙으로 깎지 않는다. 사망의 손해(그 영웅의 딜·패시브 버프·면역 갱신 상실)는
//   점수에 이미 들어 있으므로 점수로만 고르고, 죽는 영웅은 권능 반지 → 생존 장비 순으로 "살리면 점수가 오를 때만" 손본다.
//   사망이 점수를 얼마나 깎는지는 리포트의 「사망 영향」에서 영웅별로 잰다. `페널티1000000`으로 예전 동작(사망 1명당 감점).
double penalty = double.TryParse(Val("페널티"), out var pv) ? pv : 0;
int caSeeds = int.TryParse(Val("반격시드"), out var cs) && cs > 0 ? cs : day == "금요일" ? 10 : day == "일요일" ? 4 : 1;
// 평가 시드 기본 16(전 요일, 2026-12-09): 적 난수 1판으로 탐색하면 그 한 판에만 살아남는 빌드를 고른다
//   (목요일 18.56M → 48시드 평균 11.20M·사망 없는 판 5/48, 토요일 17.17M → 11.16M·2/48). `평가시드1`로 예전 동작.
int evalSeeds = int.TryParse(Val("평가시드"), out var es) && es > 0 ? es : 16;
// 표본평가 — 평가 시드 각각을 추첨 판(치명·약점·단일 타격 대상을 실제로 추첨)으로 돌려 그 평균을 탐색 점수로 쓴다(SiegeOptimizerConfig.EvalSampled).
//   전 요일 기본 켬(일요일 2026-12-08, 나머지 요일 2026-12-09 유저 승인): 기댓값 판으로 고른 일요일 빌드는 추첨 판에서 무너지고
//   (기댓값 13.51M → 추첨 평균 6.19M), 적 난수 1판으로 고른 목·토 빌드는 다른 판에서 메인 딜러가 죽는다.
//   총점의 뜻 = "추첨 판 평균(평가 시드 수만큼)" — 이전에 저장된 빌드의 저장 점수(기댓값·1판)와는 뜻이 다르고,
//   저장 빌드 갱신은 추첨 평균(200판)으로 비교한다. `표본평가끔` = 예전 기댓값 평가.
bool evalSampled = !args.Contains("표본평가끔");
// 표본 판정 — 빌드를 기댓값 판이 아니라 "실제로 추첨한 판의 평균"으로 고른다(공격력 순위·수령 자급 단계의 채택 + 저장 빌드 갱신).
//   전 요일 기본 켬: 기댓값 판은 약점이 안 터진 타격이 친위대로 흩어지는 것을 이득으로 계산해 약확을 버프에 기댄 빌드를 높게 친다.
//   `표본판정=64`(단계 안 표본 수) · `표본판정끔`. 저장 빌드 비교는 JUDGE_FINAL판.
//   `표본판정끔`으로 탐색하면 저장 빌드를 기댓값 점수로 비교하게 되므로(추첨 평균 기준 저장 빌드를 덮을 수 있음) `프로필=이름` 필수 — 아래 탐색 진입부에서 막는다.
int judgeN = args.Contains("표본판정끔") ? 0 : int.TryParse(Val("표본판정="), out var jn0) && jn0 > 0 ? jn0 : 64;
const int JUDGE_FINAL = 200;

var stage = EnemyDb.SiegeStages[day];
var pet = PetDb.GetByName(petName);
string profile = $"{TRANS}초월_{petName}" + (awaken == !lowSpec ? "" : awaken ? "_각성" : "_노각성") + (ingame ? "" : "_dw") + (noAwkSkill ? "_각성기끔" : "") + (immortalSearch ? "_불사" : "") + (profTag != null ? "_" + profTag : "") + (quick ? "_quick" : "");
string teamKey = string.Join("-", teamNames.Select(n => CharacterDb.Characters.First(c => c.Name == n)).OrderBy(c => c.Id).Select(c => c.Name));
string repoRoot = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
string outDir = System.IO.Path.Combine(repoRoot, "results", "siege");
string RouteName(SiegeSearchRoute r) => r == SiegeSearchRoute.Standard ? "정석" : "고점";
string PathFor(SiegeSearchRoute r) => System.IO.Path.Combine(outDir, $"build_{day}_{profile}{(r == SiegeSearchRoute.Standard ? "_정석" : "")}_{teamKey}.json");

BattleCharacter Hero(string name)
{
    var c = CharacterDb.Characters.First(x => x.Name == name);
    c.ExclusiveWeapon = quick && !lowSpec ? ExclusiveWeaponDb.Universal(magic: c.AttackType == AttackType.Magic) : null;
    return new BattleCharacter
    {
        Character = c, IsSkillEnhanced = true, TranscendLevel = TRANS, IsAwakened = awaken && c.HasAwakening,
        PotentialAtkLevel = POT, PotentialDefLevel = POT, PotentialHpLevel = POT, Equipment = null,
    };
}

SiegeOptimizerConfig MakeCfg(List<BattleCharacter> team, List<List<RotationDecision>> seeds)
{
    var cfg = new SiegeOptimizerConfig
    {
        FixedMembers = team, Candidates = new List<BattleCharacter>(), PartySize = 5, SiegeStage = stage,
        AllyPet = pet, PetStar = 6, PetEnhance = 3, PetOptionAtkRate = PETPOT, MaxTurns = 70,
        AutoEquip = true, SearchExclusiveWeapon = !quick && !lowSpec, EnableSurvivalRings = !quick && !lowSpec,
        FloorFirstGear = true, AllyDeathPenalty = penalty, OptimizeRotation = true, InGameBuffTargeting = ingame,
        ForcedFormation = formationArg, ForcedBackRow = backArg,
        CounterattackSearchSeeds = caSeeds, EvalSeeds = evalSeeds, EvalSampled = evalSampled,
        SeedRotations = seeds != null && seeds.Count > 0 ? seeds : null,
        DiagAlliesImmortal = immortalSearch,
        EnemyCooldownFromCastStart = args.Contains("적쿨시작"),   // [진단] 적 스킬 쿨을 시전 시작부터 카운트
        EnemySkill1CooldownFromCastStart = !args.Contains("적1쿨완료"),   // [진단] 예전 규칙(1스킬도 완료 후부터)로 재생
    };
    if (quick)
    {
        // 동작 확인용 축소 탐색 — 정석 = 로테 다듬기까지, 고점 = + 공격력 순위
        cfg.RotationBeamWidth = 4; cfg.RotationMaxDepth = 28; cfg.QuickGear = true;
        cfg.PolishRotation = true;
        cfg.SearchAtkRank = route == SiegeSearchRoute.Peak && !args.Contains("norank");
    }
    else
    {
        cfg.RotationBeamWidth = 10; cfg.RotationMaxDepth = 36; cfg.CoordinateAscentGear = true;
        cfg.ApplyRoute(route);
        if (args.Contains("nopolish")) cfg.PolishRotation = false;
        if (args.Contains("nosurv")) cfg.SearchAggressiveSurvival = false;
        if (args.Contains("noedit")) cfg.SearchEditSurvival = false;
        if (args.Contains("norank")) cfg.SearchAtkRank = false;
        if (args.Contains("noorder")) cfg.SearchActionOrder = false;
        if (args.Contains("nospd")) cfg.SearchSpeedLead = false;
    }
    // 공격력 순위 단계의 같은 수령자 생략 — `순위전체` = 생략 끔(예전처럼 전부 탐색), `순위검증` = 생략 대상도 탐색해 결과 차이를 로그에 남김
    if (args.Contains("디버프옛규칙")) cfg.DebuffOverwriteOnlyIfLower = false;   // [비교] 덮어쓰기 규칙 이전 모델(출처별 유지·큰 값만)
    if (args.Contains("대상추첨끔")) cfg.SampleSingleTarget = false;            // 표본 판에서 단일 타격 대상을 추첨하지 않고 기댓값으로 나눔(이전 동작)
    if (args.Contains("동률갱신")) cfg.DebuffEqualValueRefreshes = true;        // 같은 값 재적용이 지속 턴을 갱신한다고 볼 때
    if (args.Contains("순위전체")) cfg.AtkRankSkipEquivalent = false;
    if (args.Contains("순위검증")) cfg.AtkRankVerifySkip = true;
    if (args.Contains("수령자급끔")) cfg.AtkRankRefitGear = false;             // 수령자를 바꿀 때 부옵을 다시 맞추는 단계 끔(이전 동작: 장비 고정 비교만)
    if (args.Contains("부옵다듬기끔")) cfg.SearchSubPolish = false;             // 고점 경로 마지막의 부옵 다듬기 단계 끔
    if (int.TryParse(Val("자급최대="), out var rfm) && rfm > 0) cfg.AtkRankRefitMax = rfm;   // 부옵을 다시 맞춰 볼 수령 순서 수(기본 4)
    cfg.JudgeSamples = judgeN;
    return cfg;
}

// ── 엔진 소스 해시(저장 당시 코드와 지금 코드가 같은지 표시용) ──
string EngineHash()
{
    try
    {
        char sep = System.IO.Path.DirectorySeparatorChar;
        var files = new[] { "Services", "Models", "DB" }.Select(d => System.IO.Path.Combine(repoRoot, d))
            .Where(System.IO.Directory.Exists)
            .SelectMany(d => System.IO.Directory.EnumerateFiles(d, "*.cs", System.IO.SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{sep}obj{sep}") && !f.Contains($"{sep}bin{sep}"))
            .OrderBy(f => f, StringComparer.Ordinal).ToList();
        using var sha = System.Security.Cryptography.SHA256.Create();
        using var ms = new System.IO.MemoryStream();
        foreach (var f in files)
        {
            var hdr = Encoding.UTF8.GetBytes(System.IO.Path.GetRelativePath(repoRoot, f).Replace('\\', '/') + "\n");
            ms.Write(hdr, 0, hdr.Length);
            var body = System.IO.File.ReadAllBytes(f);
            ms.Write(body, 0, body.Length);
        }
        ms.Position = 0;
        return "sha256:" + Convert.ToHexString(sha.ComputeHash(ms)).ToLowerInvariant()[..16];
    }
    catch { return null; }
}
string GitHead()
{
    try
    {
        var psi = new System.Diagnostics.ProcessStartInfo("git", "rev-parse --short HEAD")
        { WorkingDirectory = repoRoot, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = System.Diagnostics.Process.Start(psi);
        string o = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit();
        return p.ExitCode == 0 ? o : null;
    }
    catch { return null; }
}
string engineHash = EngineHash();
string gitHead = GitHead();

// ── 시도 기록 (SiegeTrialStore) — 탐색이 평가한 후보를 도태된 것까지 전부 trials_*.jsonl 에 덧붙인다 ──
string trialPath = System.IO.Path.Combine(outDir, $"trials_{day}_{profile}_{teamKey}.jsonl");
if (args.Contains("시도"))
{
    var all = SiegeTrialStore.Load(trialPath);
    Console.WriteLine($"═══ 시도 기록 {day} [{teamKey}] {profile} — {all.Count}줄");
    Console.WriteLine($"    {trialPath}");
    if (all.Count == 0) { Console.WriteLine("기록이 없습니다. 먼저 탐색을 돌리세요."); return; }
    string Line(SiegeTrialRecord t) => $"{t.Score,12:N0} (랭크 {t.RankScore,12:N0}, 사망 {t.DeathCount:0.#}) · {t.Formation?.Replace(" 진형", "")}·후열 {string.Join("+", t.BackRow)} · 순서 {string.Join(",", t.Order)} · {t.Phase}{(t.ForcedBuffOrder != null ? $" [가정: 버프 수령 {string.Join(">", t.ForcedBuffOrder)}]" : "")} · 출발 {t.StartOrder}";
    double Median(List<double> v) { v.Sort(); return v.Count == 0 ? 0 : v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2; }
    var uniq = all.GroupBy(t => t.EngineHash + t.Fingerprint).Select(g => g.OrderByDescending(t => t.Adopted).First()).ToList();
    Console.WriteLine($"서로 다른 빌드 {uniq.Count}개 (그중 버프 수령자 강제 가정 {uniq.Count(t => t.ForcedBuffOrder != null)}개) · 단계 채택 기록 {all.Count(t => t.Adopted)}줄 · 엔진 {string.Join(", ", all.GroupBy(t => t.EngineHash).Select(g => $"{g.Key}×{g.Count()}"))}");
    int mismatch = all.Count(t => t.ReplayScore != null && Math.Abs(t.ReplayScore.Value - t.Score) > 1);
    if (mismatch > 0) Console.WriteLine($"  ⚠ 재생 점수가 기록 점수와 다른 줄 {mismatch}개 (N시드 평균 요일이면 정상)");
    Console.WriteLine();
    Console.WriteLine("──── 출발 순서별 ────");
    foreach (var g in all.GroupBy(t => t.StartOrder))
        Console.WriteLine($"  {g.Key}: {g.Count()}줄 · 랭크 최저 {g.Min(t => t.RankScore):N0} / 중앙 {Median(g.Select(t => t.RankScore).ToList()):N0} / 최고 {g.Max(t => t.RankScore):N0}");
    Console.WriteLine();
    Console.WriteLine("──── 단계별 (평가된 후보) ────");
    foreach (var g in all.Where(t => !t.Adopted).GroupBy(t => t.Phase))
        Console.WriteLine($"  {g.Key}: {g.Count()}건 · 랭크 최저 {g.Min(t => t.RankScore):N0} / 중앙 {Median(g.Select(t => t.RankScore).ToList()):N0} / 최고 {g.Max(t => t.RankScore):N0}");
    Console.WriteLine();
    Console.WriteLine("──── 랭크 상위 5 ────");
    foreach (var t in uniq.OrderByDescending(t => t.RankScore).Take(5)) Console.WriteLine("  " + Line(t));
    Console.WriteLine("──── 랭크 하위 5 ────");
    foreach (var t in uniq.OrderBy(t => t.RankScore).Take(5)) Console.WriteLine("  " + Line(t));
    if (args.Contains("검증"))
    {
        // 기록에서 빌드를 되살려 다시 돌렸을 때 기록된 점수가 그대로 나오는지 — 나중에 누수 분석이 이 기록을 재생해서 쓸 수 있는지 확인
        Console.WriteLine();
        Console.WriteLine("──── 재생 검증 (지금 엔진으로 기록된 시도만) ────");
        int ok = 0, bad = 0;
        foreach (var t in uniq.Where(t => t.EngineHash == engineHash))
        {
            var party = SiegeBuildStore.ToParty(t.Build);
            var plan = SiegeBuildStore.ToPlan(t.Build, party);
            var c = MakeCfg(party, null);
            if (t.ForcedBuffOrder != null)
            {
                c.HighestAtkAllyOrder = t.ForcedBuffOrder.Select(n => party.FindIndex(p => p.Character.Name == n)).ToList();
                c.HighestAtkAllyOverrideCdrOnly = t.ForcedCdrOnly;
            }
            var r = SiegeOptimizer.EvaluateBuild(c, party, t.Build.Formation, plan);
            if (Math.Abs(r.TotalScore - t.Score) <= 1) ok++;
            else { bad++; Console.WriteLine($"  ✗ {t.Phase} #{t.Seq} (출발 {t.StartOrder}): 기록 {t.Score:N0} → 재생 {r.TotalScore:N0}"); }
        }
        Console.WriteLine($"  일치 {ok}건 · 불일치 {bad}건" + (ok + bad < uniq.Count ? $" · 이전 엔진 기록 {uniq.Count - ok - bad}건은 건너뜀" : ""));
    }
    return;
}
// ── 누수 장부·반사실 공용 ──
int W(string s) => s.Sum(ch => ch >= 0x1100 ? 2 : 1);
string PadL(string s, int w) => new string(' ', Math.Max(0, w - W(s))) + s;
string PadR(string s, int w) => s + new string(' ', Math.Max(0, w - W(s)));

// 기록된 시도를 빌드(지문)당 한 번씩 누수 장부를 켜고 다시 돌린다 — 채택 기록·최근 기록 우선
List<(SiegeTrialRecord T, SiegeLeakRecord R)> BuildLeakRecs(List<SiegeTrialRecord> trials, out int recalcBad)
{
    var uniq = trials.GroupBy(t => t.Fingerprint).Select(g => g.OrderByDescending(t => t.Adopted).ThenByDescending(t => t.At).First()).ToList();
    var adoptedFp = trials.Where(t => t.Adopted).Select(t => t.Fingerprint).ToHashSet();
    var finalFp = trials.Where(t => t.Adopted).GroupBy(t => t.EngineHash + "|" + t.StartOrder)
        .Select(g => g.OrderByDescending(t => t.At).ThenByDescending(t => t.Seq).First().Fingerprint).ToHashSet();
    var list = new List<(SiegeTrialRecord, SiegeLeakRecord)>();
    recalcBad = 0;
    foreach (var t in uniq)
    {
        var party = SiegeBuildStore.ToParty(t.Build);
        var plan = SiegeBuildStore.ToPlan(t.Build, party);
        var c = MakeCfg(party, null);
        if (t.ForcedBuffOrder != null)
        {
            c.HighestAtkAllyOrder = t.ForcedBuffOrder.Select(n => party.FindIndex(p => p.Character.Name == n)).ToList();
            c.HighestAtkAllyOverrideCdrOnly = t.ForcedCdrOnly;
        }
        var r = SiegeOptimizer.ReplayWithCasts(c, party, t.Build.Formation, plan, leak: true);
        recalcBad += r.Leak.RecalcMismatch;
        list.Add((t, new SiegeLeakRecord
        {
            Fingerprint = t.Fingerprint, Score = t.Score, RankScore = t.RankScore, DeathCount = t.DeathCount,
            Phase = t.Phase, StartOrder = t.StartOrder, Adopted = adoptedFp.Contains(t.Fingerprint), Final = finalFp.Contains(t.Fingerprint),
            ForcedBuffOrder = t.ForcedBuffOrder, Formation = t.Formation, BackRow = t.BackRow, Order = t.Order,
            ReplayOk = Math.Abs(r.TotalScore - (t.ReplayScore ?? t.Score)) <= 1, ReplayScore = Math.Round(r.TotalScore), Leak = r.Leak,
        }));
    }
    return list;
}

// 한 전투의 누수 장부 상세(기준 상태 · 계수 누수 · 깎인 딜 · 사망 · 행별 누수)
void PrintLeakDetail(SiegeLeakLedger L)
{
    string P(double v) => L.Score > 0 ? $"{v / L.Score * 100:0.0}%" : "-";
    Console.WriteLine($"  점수 {L.Score:N0} = 타격 {L.HitScored:N0} + DoT {L.DotScored:N0} · 아군 스킬턴 {L.SkillTurns}회(폴백 {L.Fallbacks} · 홀드 {L.Holds})");
    Console.WriteLine("  기준이 된 최고 상태(전투 중 값이 변한 것만): " + (L.Best.Count == 0 ? "없음" : string.Join(" · ", L.Best.Select(kv => $"{kv.Key} {kv.Value:0.#}"))));
    Console.WriteLine("  계수 누수: " + string.Join(" · ", L.Factor.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value:N0}({P(kv.Value)})"))
        + $" │ 동시 {L.AllBest:N0}({P(L.AllBest)})");
    if (L.Lost.Count > 0) Console.WriteLine("  깎인 딜: " + string.Join(" · ", L.Lost.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value:N0}({P(kv.Value)})")));
    if (L.DeadTurns.Count > 0) Console.WriteLine("  사망: " + string.Join(" · ", L.DeadTurns.Select(kv => $"{kv.Key} {kv.Value}턴")) + $" → 추정 손실 {L.DeathLossEst:N0}({P(L.DeathLossEst)})");
    if (L.IdleSec.Count > 0) Console.WriteLine("  쿨이 돈 뒤 대기(초, 참고): " + string.Join(" · ", L.IdleSec.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} {kv.Value:0.#}")));
    Console.WriteLine();
    Console.WriteLine("  " + PadR("스텝", 5) + PadR("턴", 4) + PadR("영웅", 10) + PadR("스킬", 26) + PadL("점수", 12) + PadL("동시 누수", 12) + "  누수 큰 계수 / 깎인 딜");
    foreach (var row in L.Rows)
    {
        string fs = string.Join(" · ", row.Factor.Where(kv => kv.Value >= 1).OrderByDescending(kv => kv.Value).Take(4).Select(kv => $"{kv.Key} {kv.Value:N0}"));
        string ls = row.Lost == null ? "" : string.Join(" · ", row.Lost.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key} −{kv.Value:N0}"));
        if (row.Targets != null) ls = ls.Length > 0 ? $"{ls} │ {row.Targets}" : row.Targets;
        Console.WriteLine("  " + PadR(row.Step >= 0 ? row.Step.ToString() : "-", 5) + PadR(row.Turn >= 0 ? $"T{row.Turn}" : "-", 4) + PadR(row.Hero ?? "", 10) + PadR(row.Skill ?? "", 26)
            + PadL(row.Scored.ToString("N0"), 12) + PadL(row.AllBest.ToString("N0"), 12) + "  " + fs + (fs.Length > 0 && ls.Length > 0 ? " │ " : "") + ls);
    }
}

// ── 누수 장부: 기록된 시도를 다시 돌려 "그 전투의 최고 상태 대비 덜 들어간 딜"을 계수별로 계산 (SiegeLeakLedger) ──
//   `누수` = 구간 평균 + 상·하위 시도 + 최고 빌드 상세.  `상세=N` = 랭크 N위 시도의 상세.
string leakPath = System.IO.Path.Combine(outDir, $"leaks_{day}_{profile}_{teamKey}.jsonl");
if (args.Contains("누수"))
{
    var all = SiegeTrialStore.Load(trialPath);
    Console.WriteLine($"═══ 누수 장부 {day} [{teamKey}] {profile}");
    if (all.Count == 0) { Console.WriteLine($"시도 기록이 없습니다({trialPath}). 먼저 탐색을 돌리세요."); return; }
    var recs = BuildLeakRecs(all, out int recalcBad).Select(x => x.R).ToList();
    SiegeLeakStore.Save(leakPath, recs);

    var good = recs.Where(x => x.ReplayOk).OrderByDescending(x => x.RankScore).ToList();
    int bad = recs.Count - good.Count;
    Console.WriteLine($"시도 {recs.Count}개 재생 · 점수 재현 {good.Count}개" + (bad > 0 ? $" · 재현 안 됨 {bad}개(다른 엔진의 기록 — 아래 표에서 제외)" : "")
        + (recalcBad > 0 ? $" · ⚠ 재계산이 원래 계산과 어긋난 타격 {recalcBad}건" : " · 타격 재계산 전부 일치"));
    Console.WriteLine($"    → {leakPath}");
    if (good.Count == 0) return;
    Console.WriteLine();
    Console.WriteLine("값은 전부 그 시도 점수 대비 %.");
    Console.WriteLine("  계수 누수 = 그 계수 하나만 그 전투의 최고 상태였다면 더 들어갔을 딜(타격별 재계산). '동시' = 전 계수가 함께 최고였다면.");
    Console.WriteLine("  깎인 딜  = 계산된 피해 중 점수가 되지 못한 몫(면역·무효·링크·보호막·오버킬).");
    Console.WriteLine("  사망     = 죽어 있던 턴 합 / 추정 손실(그 영웅의 생존 중 턴당 딜 × 죽은 턴 — 지원 영웅의 버프 손실은 빠짐).");

    string[] lostKeys = { "면역", "무효", "링크", "보호막", "오버킬", "피해1고정" };
    var useF = SiegeLeakRecorder.Factors.Where(f => good.Any(x => x.Leak.Factor.GetValueOrDefault(f) > 0)).ToArray();
    var useL = lostKeys.Where(l => good.Any(x => x.Leak.Lost.GetValueOrDefault(l) > 0)).ToArray();
    double Pct(SiegeLeakRecord x, double v) => x.Leak.Score > 0 ? v / x.Leak.Score * 100 : 0;
    // 한 시도의 열 값(%): 계수들 | 동시 | 깎인 딜들 | 사망턴 | 사망손실 | 폴백 | 홀드
    double[] Cols(SiegeLeakRecord x) => useF.Select(f => Pct(x, x.Leak.Factor.GetValueOrDefault(f)))
        .Append(Pct(x, x.Leak.AllBest))
        .Concat(useL.Select(l => Pct(x, x.Leak.Lost.GetValueOrDefault(l))))
        .Append(x.Leak.DeadTurns.Values.Sum()).Append(Pct(x, x.Leak.DeathLossEst))
        .Append(x.Leak.Fallbacks).Append(x.Leak.Holds).ToArray();
    int nF = useF.Length, nL = useL.Length;
    string Header(string first) => PadR(first, 34) + PadL("점수", 12) + PadL("사망", 5) + " │" + string.Concat(useF.Select(f => PadL(f, 9))) + " │" + PadL("동시", 7)
        + " │" + string.Concat(useL.Select(l => PadL(l, 8))) + " │" + PadL("사망턴", 7) + PadL("사망손실", 9) + " │" + PadL("폴백", 5) + PadL("홀드", 5);
    string Fmt(string first, double score, double deaths, double[] v)
    {
        var sb = new StringBuilder();
        sb.Append(PadR(first, 34)).Append(PadL(score.ToString("N0"), 12)).Append(PadL(deaths.ToString("0.#"), 5)).Append(" │");
        for (int i = 0; i < nF; i++) sb.Append(PadL(v[i].ToString("0.0"), 9));
        sb.Append(" │").Append(PadL(v[nF].ToString("0.0"), 7)).Append(" │");
        for (int i = 0; i < nL; i++) sb.Append(PadL(v[nF + 1 + i].ToString("0.0"), 8));
        sb.Append(" │").Append(PadL(v[nF + 1 + nL].ToString("0.#"), 7)).Append(PadL(v[nF + 2 + nL].ToString("0.0"), 9));
        sb.Append(" │").Append(PadL(v[nF + 3 + nL].ToString("0.#"), 5)).Append(PadL(v[nF + 4 + nL].ToString("0.#"), 5));
        return sb.ToString();
    }
    string Tag(SiegeLeakRecord x) => (x.ForcedBuffOrder != null ? "가정" : x.Final ? "최종" : x.Adopted ? "채택" : "후보");

    // 구간 평균 — 실제 빌드(버프 수령자 강제 가정이 아닌 것)만. 수가 적으면 전부.
    var real = good.Where(x => x.ForcedBuffOrder == null).ToList();
    var pool = real.Count >= 8 ? real : good;
    Console.WriteLine();
    Console.WriteLine($"──── 구간 평균 (랭크 순 · {(pool == real ? $"실제 빌드 {real.Count}개, 가정 평가 {good.Count - real.Count}개 제외" : $"전체 {good.Count}개")}) ────");
    Console.WriteLine(Header("구간"));
    int q = Math.Max(1, pool.Count / 4);
    var groups = new (string Name, List<SiegeLeakRecord> Items)[]
    {
        ($"상위 25% ({q})", pool.Take(q).ToList()),
        ($"중간 ({pool.Count - 2 * q})", pool.Skip(q).Take(Math.Max(0, pool.Count - 2 * q)).ToList()),
        ($"하위 25% ({q})", pool.Skip(Math.Max(0, pool.Count - q)).ToList()),
    };
    double[] Avg(List<SiegeLeakRecord> items)
    {
        var rows = items.Select(Cols).ToList();
        return Enumerable.Range(0, rows[0].Length).Select(i => rows.Average(r => r[i])).ToArray();
    }
    double[] topAvg = null, botAvg = null;
    foreach (var g in groups.Where(g => g.Items.Count > 0))
    {
        var a = Avg(g.Items);
        if (topAvg == null) topAvg = a;
        botAvg = a;
        Console.WriteLine(Fmt(g.Name, g.Items.Average(x => x.Score), g.Items.Average(x => x.DeathCount), a));
    }
    if (topAvg != null && botAvg != null && pool.Count >= 4)
        Console.WriteLine(Fmt("하위 − 상위", groups[2].Items.Average(x => x.Score) - groups[0].Items.Average(x => x.Score),
            groups[2].Items.Average(x => x.DeathCount) - groups[0].Items.Average(x => x.DeathCount),
            botAvg.Zip(topAvg, (b, a) => b - a).ToArray()));

    Console.WriteLine();
    int show = Math.Min(8, good.Count);
    Console.WriteLine($"──── 랭크 상위 {show} ────");
    Console.WriteLine(Header("구분·단계"));
    foreach (var x in good.Take(show)) Console.WriteLine(Fmt($"{Tag(x)} {x.Phase}", x.Score, x.DeathCount, Cols(x)));
    if (good.Count > show)
    {
        Console.WriteLine($"──── 랭크 하위 {show} ────");
        foreach (var x in good.Skip(Math.Max(show, good.Count - show))) Console.WriteLine(Fmt($"{Tag(x)} {x.Phase}", x.Score, x.DeathCount, Cols(x)));
    }

    // 상세 — 기본은 실제 빌드 중 랭크 1위
    int detailRank = int.TryParse(Val("상세="), out var dr) && dr >= 1 && dr <= good.Count ? dr : 0;
    var d = detailRank > 0 ? good[detailRank - 1] : (real.FirstOrDefault() ?? good[0]);
    Console.WriteLine();
    Console.WriteLine($"──── 상세: 랭크 {good.IndexOf(d) + 1}위 · {d.Score:N0} (사망 {d.DeathCount:0.#}) · {Tag(d)} {d.Phase} · {d.Formation?.Replace(" 진형", "")}·후열 {string.Join("+", d.BackRow ?? new())} · 순서 {string.Join(",", d.Order ?? new())}"
        + (d.ForcedBuffOrder != null ? $" · [가정: 버프 수령 {string.Join(">", d.ForcedBuffOrder)}]" : "") + " ────");
    PrintLeakDetail(d.Leak);
    return;
}

// ── 반사실 확인: 한 시도의 스킬 순서에서 행동 하나만 바꿔(장비·자리 그대로) 다시 돌린다 (SiegeCounterfactual) ──
//   누수 장부가 가리킨 누수가 실제로 되찾을 수 있는 딜인지 확인한다. Δ점수 = Δ상한 − Δ누수 로 분해.
//   `반사실` = 실제 빌드 랭크 1위 기준.  `상세=N` = 랭크 N위 시도 기준.  `연쇄=N` = 가장 좋은 편집을 최대 N번 이어 적용(기본 6, 0=안 함).
//   `표시=N` = 편집 목록 줄 수(기본 12).  `저장` = 연쇄 결과가 저장된 고점 빌드보다 높으면 build_*.json 을 그 빌드로 바꾼다.
//   `불사` = [진단] 아군이 피해를 받지 않는 조건에서 비교(기준도 같은 조건) — 생존을 빼고 "딜만 보면 되찾을 수 있는가"를 본다.
//   `보강[=N]` = 순서를 고정하고 실제 조건에서 생존 반지·생존 장비를 다시 맞춘 뒤(SiegeOptimizer.RefitSurvival) 기준과 비교.
//                `불사 보강` = 불사 연쇄로 찾은 순서 하나.  `보강`만 = 점수는 오르는데 사망이 늘어 진 단일 편집 상위 N개(기본 3).
//                기준보다 나으면 counterfactual_*.json 으로 남긴다(`저장`이면 고점 빌드도 갱신).
if (args.Contains("반사실"))
{
    var all = SiegeTrialStore.Load(trialPath);
    Console.WriteLine($"═══ 반사실 확인 {day} [{teamKey}] {profile}");
    if (all.Count == 0) { Console.WriteLine($"시도 기록이 없습니다({trialPath}). 먼저 탐색을 돌리세요."); return; }
    var pairs = BuildLeakRecs(all, out _);
    var good = pairs.Where(x => x.R.ReplayOk).OrderByDescending(x => x.R.RankScore).ToList();   // `누수`의 랭크 번호와 같은 순서
    if (good.Count == 0) { Console.WriteLine("지금 엔진으로 점수가 재현되는 시도가 없습니다. 탐색을 다시 돌리세요."); return; }
    int pickRank = int.TryParse(Val("상세="), out var pr0) && pr0 >= 1 && pr0 <= good.Count ? pr0 : 0;
    var pick = pickRank > 0 ? good[pickRank - 1] : (good.FirstOrDefault(x => x.R.ForcedBuffOrder == null).T != null ? good.First(x => x.R.ForcedBuffOrder == null) : good[0]);
    int chainMax = int.TryParse(Val("연쇄="), out var cm) && cm >= 0 ? cm : 6;
    int showN = int.TryParse(Val("표시="), out var sn2) && sn2 > 0 ? sn2 : 12;
    var bt = pick.T;

    // 기준 시도를 되살린다 (전용장비를 DB 영웅에 다시 꽂으므로 다른 빌드를 되살린 뒤에는 다시 불러야 한다)
    var party = SiegeBuildStore.ToParty(bt.Build);
    var basePlan = SiegeBuildStore.ToPlan(bt.Build, party);
    var cfgCf = MakeCfg(party, null);
    if (bt.ForcedBuffOrder != null)
    {
        cfgCf.HighestAtkAllyOrder = bt.ForcedBuffOrder.Select(n => party.FindIndex(p => p.Character.Name == n)).ToList();
        cfgCf.HighestAtkAllyOverrideCdrOnly = bt.ForcedCdrOnly;
    }
    bool immortal = args.Contains("불사");
    cfgCf.DiagAlliesImmortal = immortal;
    string formation = bt.Build.Formation;
    var swCf = System.Diagnostics.Stopwatch.StartNew();
    var baseRun = SiegeCounterfactual.Run(cfgCf, party, formation, basePlan);
    string Sg(double v) => v.ToString("+#,0;-#,0;0");
    string PctOf(double v, double of) => of > 0 ? $"{v / of * 100:0.0}%" : "-";

    Console.WriteLine($"기준: 랭크 {good.IndexOf(pick) + 1}위 · {bt.Phase} · {bt.Formation?.Replace(" 진형", "")}·후열 {string.Join("+", bt.BackRow)} · 순서 {string.Join(",", bt.Order)}"
        + (bt.ForcedBuffOrder != null ? $" · [가정: 버프 수령 {string.Join(">", bt.ForcedBuffOrder)}]" : ""));
    if (immortal) Console.WriteLine($"  [진단: 불사] 아군이 피해를 받지 않는 조건 — 기록된 점수 {bt.Score:N0}(사망 {bt.DeathCount:0.#})와 다른 값이며, 아래 비교는 전부 이 조건 안에서의 차이다.");
    Console.WriteLine($"  점수 {baseRun.Score:N0} (랭크 {baseRun.Rank:N0}, 사망 {baseRun.Deaths}) · 동시 누수 {baseRun.AllBest:N0}({PctOf(baseRun.AllBest, baseRun.Score)}) · 상한 {baseRun.Ceiling:N0}");
    Console.WriteLine();
    Console.WriteLine("스킬 순서에서 행동 하나만 바꾸고 장비·자리는 그대로 둔 채 다시 돌린 결과.");
    Console.WriteLine("  상한 = 점수 + 동시 누수 = 그 전투의 모든 타격이 그 전투의 최고 상태로 들어갔을 때의 점수.");
    Console.WriteLine("  Δ점수 = Δ상한 − Δ누수.  Δ누수 < 0 = 누수를 막음.  Δ상한 < 0 = 얻을 수 있던 딜 자체가 줄어듦(버스트 횟수·최고 상태·사망).");
    Console.WriteLine("  편집 표기의 #번호·턴은 그 줄이 출발한 순서(기준 또는 연쇄의 직전 단계) 기준.");

    // 한 플랜에서 나오는 단일 편집 전부를 돌린다
    (List<SiegeCounterfactualRun> Runs, Func<int, string> Label) Sweep(SiegeCounterfactualRun from)
    {
        var turnOf = from.Leak.Rows.Where(r => r.Step >= 0).GroupBy(r => r.Step).ToDictionary(g => g.Key, g => g.First().Turn);
        string Label(int i) => i < from.Plan.Count
            ? $"#{i}{(turnOf.TryGetValue(i, out var tn) ? $" T{tn}" : "")} {SiegeCounterfactual.CastName(from.Plan[i], party)}" : $"#{i}";
        var edits = SiegeCounterfactual.SingleEdits(from.Plan, from.Leak.SkillTurns, party);
        var runs = edits.Select(e => SiegeCounterfactual.Run(cfgCf, party, formation, e.Plan, e)).ToList();
        return (runs, Label);
    }
    bool Better(SiegeCounterfactualRun a, SiegeCounterfactualRun b) => SiegeOptimizer.IsBetterBuild(a.Score, a.Rank, b.Score, b.Rank);
    string EditLine(SiegeCounterfactualRun v, SiegeCounterfactualRun from, Func<int, string> label) =>
        PadL(Sg(v.Score - from.Score), 11) + PadL(Sg(v.Rank - from.Rank), 11) + PadL(v.Deaths.ToString(), 5)
        + PadL(Sg(v.AllBest - from.AllBest), 11) + PadL(Sg(v.Ceiling - from.Ceiling), 11) + PadL(v.Leak.Fallbacks.ToString(), 5)
        + "  " + SiegeCounterfactual.Describe(v.Edit, party, label);
    string EditHeader() => PadL("Δ점수", 11) + PadL("Δ랭크", 11) + PadL("사망", 5) + PadL("Δ누수", 11) + PadL("Δ상한", 11) + PadL("폴백", 5) + "  편집";

    var (runs0, label0) = Sweep(baseRun);
    var ranked0 = runs0.OrderByDescending(v => v.Rank).ThenByDescending(v => v.Score).ToList();
    Console.WriteLine();
    Console.WriteLine($"──── 한 행동만 바꾼 편집 {runs0.Count}개 ({swCf.Elapsed.TotalSeconds:F0}초) ────");
    // 결과가 기준과 같은 편집 = 바꾼 칸이 어차피 폴백(쿨)·자동으로 같은 시전이 된 경우 — 실제로는 아무것도 안 바뀐 것
    bool NoOp(SiegeCounterfactualRun v, SiegeCounterfactualRun from) => Math.Abs(v.Score - from.Score) < 1 && Math.Abs(v.AllBest - from.AllBest) < 1 && v.Deaths == from.Deaths;
    Console.WriteLine("  " + PadR("종류", 8) + PadL("개수", 6) + PadL("결과 같음", 10) + PadL("나음", 6) + PadL("사망 늘어남", 12) + PadL("최고 Δ랭크", 13) + PadL("중앙 Δ랭크", 13) + PadL("최고 Δ점수", 13));
    foreach (var g in runs0.GroupBy(v => v.Edit.Kind))
    {
        var live = g.Where(v => !NoOp(v, baseRun)).ToList();
        var ds = live.Select(v => v.Rank - baseRun.Rank).OrderBy(x => x).ToList();
        Console.WriteLine("  " + PadR(g.Key, 8) + PadL(g.Count().ToString(), 6) + PadL((g.Count() - live.Count).ToString(), 10) + PadL(live.Count(v => Better(v, baseRun)).ToString(), 6)
            + PadL(live.Count(v => v.Deaths > baseRun.Deaths).ToString(), 12)
            + PadL(ds.Count > 0 ? Sg(ds[^1]) : "-", 13) + PadL(ds.Count > 0 ? Sg(ds[ds.Count / 2]) : "-", 13) + PadL(live.Count > 0 ? Sg(live.Max(v => v.Score - baseRun.Score)) : "-", 13));
    }
    var live0 = ranked0.Where(v => !NoOp(v, baseRun)).ToList();
    Console.WriteLine($"  결과 같음 = 바꾼 칸이 폴백·자동으로 같은 시전이 되어 실제로는 아무것도 안 바뀐 편집(아래 목록에서 제외).");
    Console.WriteLine($"  로테 다듬기가 보는 수 = 교체 · 3칸 이내 맞바꿈. 이동·끼움·빼기·먼 맞바꿈은 탐색이 본 적 없는 수.");
    if (!immortal && live0.Count > 0)
        Console.WriteLine($"  실제로 바뀐 편집 {live0.Count}개 중 사망이 늘어난 것 {live0.Count(v => v.Deaths > baseRun.Deaths)}개 (평균 사망 {live0.Average(v => v.Deaths):0.0}) — 장비의 생존 여유가 이 스킬 순서에 맞춰져 있다는 뜻. 딜만 보려면 `불사`.");
    Console.WriteLine();
    Console.WriteLine($"──── 랭크 점수가 가장 오른 편집 {Math.Min(showN, live0.Count)}개 ────");
    Console.WriteLine(EditHeader());
    foreach (var v in live0.Take(showN)) Console.WriteLine(EditLine(v, baseRun, label0));

    // 누수 가설 확인: 누수가 큰 시전마다 "그 앞에 상태를 더 만들어 두는" 편집만 모아 본다
    var leakRows = baseRun.Leak.Rows.Where(r => r.Step >= 0 && r.AllBest >= baseRun.Score * 0.01).OrderByDescending(r => r.AllBest).Take(6).ToList();
    Console.WriteLine();
    Console.WriteLine("──── 누수 가설 확인: 누수가 큰 시전 앞에 뒤의 시전을 당겨 오거나(이동·맞바꿈) 새 시전을 끼우는 편집 ────");
    if (leakRows.Count == 0) Console.WriteLine("  점수의 1% 이상 새는 시전이 없습니다.");
    foreach (var row in leakRows)
    {
        var touching = runs0.Where(v => !NoOp(v, baseRun) && v.Edit.PutsSomethingBefore(row.Step)).OrderByDescending(v => v.Rank).ThenByDescending(v => v.Score).ToList();
        // 그 시전 자체가 더 세게 들어간 편집(+2% 이상)만이 "이 누수를 막은" 편집이다 — 총점까지 올라야 되찾은 것
        var stronger = touching.Where(v => { var mm = SiegeCounterfactual.MatchRow(baseRun.Leak, row, v.Leak); return mm != null && mm.Scored > row.Scored * 1.02; }).ToList();
        int nBetter = stronger.Count(v => Better(v, baseRun));
        Console.WriteLine($"  #{row.Step} T{row.Turn} {row.Hero} {row.Skill} — 점수 {row.Scored:N0} · 누수 {row.AllBest:N0}"
            + $" · 해당 편집 {touching.Count}개 · 그 시전이 더 세게 들어간 것 {stronger.Count}개 · 그중 총점(랭크)도 오른 것 {nBetter}개"
            + (stronger.Count == 0 ? " → 한 행동으로는 그 시전을 더 세게 만들지 못함"
               : nBetter > 0 ? " → 한 행동으로 되찾을 수 있음" : $" → 그 시전은 세져도 총점은 안 오름(가장 나은 것 Δ랭크 {Sg(stronger[0].Rank - baseRun.Rank)})"));
        foreach (var v in (stronger.Count > 0 ? stronger : touching).Take(3))
        {
            var m = SiegeCounterfactual.MatchRow(baseRun.Leak, row, v.Leak);
            string hit = m == null ? "그 시전이 없어짐" : $"그 시전 {row.Scored:N0} → {m.Scored:N0}(T{m.Turn}, 누수 {m.AllBest:N0})";
            Console.WriteLine($"      Δ점수 {Sg(v.Score - baseRun.Score)} = Δ상한 {Sg(v.Ceiling - baseRun.Ceiling)} − Δ누수 {Sg(v.AllBest - baseRun.AllBest)} · 사망 {v.Deaths} · 폴백 {v.Leak.Fallbacks} · {hit}");
            Console.WriteLine($"        {SiegeCounterfactual.Describe(v.Edit, party, label0)}");
        }
    }

    // 연쇄: 가장 좋은 편집을 적용하고 거기서 다시 — 한 행동씩 얼마나 되찾아지는지
    var cur = baseRun;
    var chain = new List<string>();
    if (chainMax > 0)
    {
        Console.WriteLine();
        Console.WriteLine($"──── 연쇄: 가장 좋은 편집을 적용한 뒤 거기서 다시 (최대 {chainMax}번) ────");
        var runsK = runs0; var labelK = label0;
        for (int k = 1; k <= chainMax; k++)
        {
            var bestV = runsK.Where(v => Better(v, cur)).OrderByDescending(v => v.Rank).ThenByDescending(v => v.Score).FirstOrDefault();
            if (bestV == null) { Console.WriteLine($"  {k}. 더 나은 편집 없음 — 여기서 멈춤"); break; }
            string desc = SiegeCounterfactual.Describe(bestV.Edit, party, labelK);
            Console.WriteLine($"  {k}. {desc}");
            Console.WriteLine($"       {cur.Score:N0} → {bestV.Score:N0} ({Sg(bestV.Score - cur.Score)}) · 랭크 {bestV.Rank:N0} · 사망 {bestV.Deaths} · 동시 누수 {PctOf(cur.AllBest, cur.Score)} → {PctOf(bestV.AllBest, bestV.Score)} · 상한 {Sg(bestV.Ceiling - cur.Ceiling)} · 폴백 {bestV.Leak.Fallbacks}");
            chain.Add($"{desc} : {cur.Score:N0} → {bestV.Score:N0}");
            cur = bestV;
            if (k < chainMax) (runsK, labelK) = Sweep(cur);
        }
    }

    string DeathStr(SiegeBattleResult r) => r.Deaths == null || r.Deaths.Count == 0 ? "사망 0" : $"사망 {r.Deaths.Count} (" + string.Join(", ", r.Deaths.Select(d => $"T{d.Turn} {d.AllyName}←{d.Cause} · 남은 스킬턴 {d.AllySkillTurnsLeft}")) + ")";
    bool chained = !ReferenceEquals(cur, baseRun);
    if (chained)
    {
        Console.WriteLine();
        Console.WriteLine($"──── 연쇄 결과: {baseRun.Score:N0} → {cur.Score:N0} ({Sg(cur.Score - baseRun.Score)}, {(cur.Score - baseRun.Score) / baseRun.Score * 100:+0.0;-0.0}%) · 사망 {baseRun.Deaths} → {cur.Deaths}"
            + $" · 동시 누수 {baseRun.AllBest:N0}({PctOf(baseRun.AllBest, baseRun.Score)}) → {cur.AllBest:N0}({PctOf(cur.AllBest, cur.Score)}) · 상한 {baseRun.Ceiling:N0} → {cur.Ceiling:N0} · {swCf.Elapsed.TotalSeconds:F0}초 ────");
        PrintLeakDetail(cur.Leak);
    }

    // 여기부터는 실제 조건(피해 받음) · 탐색의 채택 기준(EvaluateBuild)
    cfgCf.DiagAlliesImmortal = false;
    var realBase = SiegeOptimizer.EvaluateBuild(cfgCf, party, formation, basePlan);
    SiegeBattleResult final = null; List<RotationDecision> finalPlan = null;
    if (chained && !immortal)
    {
        final = SiegeOptimizer.EvaluateBuild(cfgCf, party, formation, cur.Plan); finalPlan = cur.Plan;
        Console.WriteLine();
        Console.WriteLine($"탐색 채택 기준 재평가: {final.TotalScore:N0} (랭크 {final.RankScore:N0}) {(Math.Abs(final.TotalScore - cur.Score) <= 1 ? "일치 ✓" : "단일 시드 값과 다름(N시드 평균 요일)")}");
    }
    if (chained && immortal)
    {
        // 딜만 보면 나은 순서가 지금 장비의 생존 여유로는 얼마나 버티는지
        var realNew = SiegeOptimizer.EvaluateBuild(cfgCf, party, formation, cur.Plan);
        Console.WriteLine();
        Console.WriteLine("──── 같은 순서를 실제 조건(피해 받음)·지금 장비로 돌리면 ────");
        Console.WriteLine($"  기준 순서: {realBase.TotalScore:N0} (랭크 {realBase.RankScore:N0}) · {DeathStr(realBase)}");
        Console.WriteLine($"  연쇄 순서: {realNew.TotalScore:N0} (랭크 {realNew.RankScore:N0}) · {DeathStr(realNew)}");
        Console.WriteLine($"  → 점수 {Sg(realNew.TotalScore - realBase.TotalScore)} · 랭크 {Sg(realNew.RankScore - realBase.RankScore)}. 불사에서의 이득 {Sg(cur.Score - baseRun.Score)}이 실제로 남으려면 이 순서에 맞춘 생존 장비가 따로 필요하다(`보강`).");
    }

    // 보강: 순서를 고정하고 생존 반지·생존 장비를 다시 맞춘 뒤 기준과 비교 — "순서 편집 + 그 순서에 맞는 생존"까지가 공정한 반사실.
    //   불사: 연쇄로 찾은 순서 하나.  실제 조건: 점수는 오르는데 사망이 늘어 랭크에서 진 단일 편집 상위 N개(`보강=N`, 기본 3).
    //   죽는 영웅에게 생존을 더하기만 하므로(필요 없어진 생존을 공격으로 되돌리지 않음) 새 순서 쪽에 불리한 하한 비교다.
    if (args.Any(a => a == "보강" || a.StartsWith("보강=")))
    {
        int refitN = int.TryParse(Val("보강="), out var rn) && rn > 0 ? rn : 3;
        var cands = new List<(string Desc, List<RotationDecision> Plan)>();
        if (immortal) { if (chained) cands.Add(("불사 연쇄 순서", cur.Plan)); }
        else
            foreach (var v in runs0.Where(v => !NoOp(v, baseRun) && v.Score > baseRun.Score && v.Deaths > baseRun.Deaths).OrderByDescending(v => v.Score).Take(refitN))
                cands.Add(($"{SiegeCounterfactual.Describe(v.Edit, party, label0)} (점수 {Sg(v.Score - baseRun.Score)} · 사망 {v.Deaths})", v.Plan));
        Console.WriteLine();
        Console.WriteLine($"──── 보강: 순서를 고정하고 생존 반지·생존 장비를 다시 맞춘 뒤 기준({realBase.TotalScore:N0}, 사망 {realBase.Deaths?.Count ?? 0})과 비교 — 후보 {cands.Count}개 ────");
        if (cands.Count == 0) Console.WriteLine(immortal ? "  불사에서도 더 나은 순서가 없어 보강할 것이 없습니다." : "  점수는 오르는데 사망이 늘어 진 편집이 없습니다.");
        SiegeBattleResult bestR = null; List<RotationDecision> bestPlan = null; string bestDesc = null;
        List<(EquipmentLoadout Eq, Accessory Acc)> bestGear = null;
        foreach (var cd in cands)
        {
            var snap = party.Select(p => (Eq: p.Equipment, Acc: p.Equipment?.Accessory)).ToList();
            var refitLog = new List<string>();
            var swR = System.Diagnostics.Stopwatch.StartNew();
            var before = SiegeOptimizer.EvaluateBuild(cfgCf, party, formation, cd.Plan);
            var refit = new SiegeOptimizer().RefitSurvival(cfgCf, party, formation, cd.Plan, refitLog);
            Console.WriteLine($"  ▷ {cd.Desc}");
            Console.WriteLine($"      보강 전: {before.TotalScore:N0} (랭크 {before.RankScore:N0}) · {DeathStr(before)}");
            foreach (var l in refitLog.Where(l => l.StartsWith("["))) Console.WriteLine("      " + l);
            Console.WriteLine($"      보강 후: {refit.TotalScore:N0} (랭크 {refit.RankScore:N0}) · {DeathStr(refit)} · {swR.Elapsed.TotalMinutes:F1}분");
            bool wins = SiegeOptimizer.IsBetterBuild(refit.TotalScore, refit.RankScore, realBase.TotalScore, realBase.RankScore);
            Console.WriteLine($"      기준 대비 점수 {Sg(refit.TotalScore - realBase.TotalScore)} · 랭크 {Sg(refit.RankScore - realBase.RankScore)} → {(wins ? "기준보다 나음" : "기준보다 낫지 않음")}");
            if (wins && (bestR == null || SiegeOptimizer.IsBetterBuild(refit.TotalScore, refit.RankScore, bestR.TotalScore, bestR.RankScore)))
            {
                bestR = refit; bestPlan = cd.Plan; bestDesc = cd.Desc;
                bestGear = party.Select(p => (p.Equipment, p.Equipment?.Accessory)).ToList();
            }
            for (int i = 0; i < party.Count; i++) { party[i].Equipment = snap[i].Eq; if (snap[i].Eq != null) snap[i].Eq.Accessory = snap[i].Acc; }
        }
        if (bestR != null)
        {
            for (int i = 0; i < party.Count; i++) { party[i].Equipment = bestGear[i].Eq; if (bestGear[i].Eq != null) bestGear[i].Eq.Accessory = bestGear[i].Acc; }
            final = bestR; finalPlan = bestPlan;
            chain.Add($"{bestDesc} + 생존 재보강 : {realBase.TotalScore:N0} → {bestR.TotalScore:N0}");
            Console.WriteLine();
            Console.WriteLine($"  → 순서 편집 + 생존 재보강으로 실제 조건에서 {realBase.TotalScore:N0} → {bestR.TotalScore:N0} ({Sg(bestR.TotalScore - realBase.TotalScore)}) · {DeathStr(bestR)}");
            PrintLeakDetail(SiegeOptimizer.ReplayWithCasts(cfgCf, party, formation, bestPlan, leak: true).Leak);
        }
        else if (cands.Count > 0)
            Console.WriteLine("  → 기준보다 나은 것이 없음: 순서를 바꿔 얻는 딜보다 그 순서를 버티는 데 드는 생존 값이 크다(더하기만 한 하한 비교).");
    }

    if (final != null && SiegeOptimizer.IsBetterBuild(final.TotalScore, final.RankScore, realBase.TotalScore, realBase.RankScore))
    {
        // 파생 자료로 빌드를 남긴다(저장된 최고 빌드는 `저장`을 줄 때만 바꾼다)
        var back = party.Where(p => p.IsBackPosition).Select(p => p.Character.Name).ToList();
        var nb = SiegeBuildStore.Capture(party, formation, back, finalPlan);
        nb.Day = day; nb.Profile = profile; nb.Route = "고점";
        nb.Score = Math.Round(final.TotalScore); nb.RankScore = Math.Round(final.RankScore); nb.Deaths = final.Deaths?.Count ?? 0;
        nb.InGameBuffTargeting = ingame; nb.EngineHash = engineHash; nb.GitCommit = gitHead; nb.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        nb.StartOrder = bt.StartOrder;
        nb.Pet = new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = 72 };
        nb.Log = new List<string> { $"[반사실 편집] 기준 {bt.Phase} {realBase.TotalScore:N0} (지문 {bt.Fingerprint})" }.Concat(chain.Select(c => "  [반사실 편집] " + c)).ToList();
        string cfPath = System.IO.Path.Combine(outDir, $"counterfactual_{day}_{profile}_{teamKey}.json");
        SiegeBuildStore.Save(cfPath, nb);
        Console.WriteLine();
        Console.WriteLine($"→ {cfPath}");
        if (args.Contains("저장") && bt.ForcedBuffOrder == null)
        {
            string peakPath = PathFor(SiegeSearchRoute.Peak);
            var saved = SiegeBuildStore.Load(peakPath);
            double sTot = double.NegativeInfinity, sRank = double.NegativeInfinity;
            if (saved != null) { var ev = Evaluate(saved); sTot = ev.Res.TotalScore; sRank = ev.Res.RankScore; }
            if (SiegeOptimizer.IsBetterBuild(final.TotalScore, final.RankScore, sTot, sRank))
            {
                if (saved != null)
                {
                    nb.History = saved.History; nb.TargetScore = saved.TargetScore;
                    nb.Stages = (saved.Stages ?? new()).ToList();
                    nb.Log = (saved.Log ?? new()).Concat(nb.Log).ToList();
                }
                nb.Stages.Add(new SiegeSavedBuild.StageDto { Name = "반사실 편집(스킬 순서)", Score = nb.Score, RankScore = nb.RankScore, Deaths = nb.Deaths, Order = string.Join(",", party.Select(p => p.Character.Name)) });
                SiegeBuildStore.Save(peakPath, nb);
                Console.WriteLine($"[저장·고점] {(saved == null ? "새 빌드" : $"갱신 {sTot:N0} →")} {final.TotalScore:N0} → {peakPath}");
            }
            else Console.WriteLine($"[유지·고점] 저장된 빌드 {sTot:N0}가 반사실 결과 {final.TotalScore:N0} 이상 — 바꾸지 않습니다.");
        }
    }
    return;
}
// ── 부옵이동: 저장된 빌드에서 한 영웅의 부옵 티어를 A → B로 옮겼을 때 점수 (같은 스킬 순서 재생, 저장 안 함) ──
//   `부옵이동=타카:치명타피해%>약점공격확률%:5` (티어 이동) / `부옵이동=타카:약점공격확률%>공격력:교체` (칸 교체) — "약확을 더 챙기면 오르나?" 같은 가정 확인용. 1티어씩 옮기며 매 단계 점수를 찍는다.
string subMoveArg = Val("부옵이동=");
if (subMoveArg != null)
{
    var mp = subMoveArg.Split(':');
    var st2 = mp.Length >= 2 ? mp[1].Split('>') : new string[0];
    int mvN = mp.Length >= 3 && int.TryParse(mp[2], out var mvn) ? mvn : 1;
    var sbM = SiegeBuildStore.Load(PathFor(route));
    if (sbM == null || st2.Length != 2) { Console.WriteLine("사용: 부옵이동=영웅:출발스탯>도착스탯:티어수 (저장된 빌드 필요)"); return; }
    var partyM = SiegeBuildStore.ToParty(sbM);
    var planM = SiegeBuildStore.ToPlan(sbM, partyM);
    var cfgM = MakeCfg(partyM, null);
    var heroM = partyM.FirstOrDefault(x => x.Character.Name == mp[0]);
    if (heroM?.Equipment == null) { Console.WriteLine($"영웅 없음: {mp[0]}"); return; }
    var bsimM = new BattleSimulator();
    var bcfgM = new BattleConfig { AllyParty = partyM, AllyPet = pet, PetStar = 6, PetEnhance = 3, PetOptionAtkRate = PETPOT, FormationName = sbM.Formation };
    string StatLine()
    {
        var stM = bsimM.InitializeCharacterState(bcfgM, heroM, partyM.IndexOf(heroM));
        var d = stM.DisplayStats;
        return $"공 {stM.FinalAtk:N0} · 치확 {d.Cri:0.#} · 치피 {d.Cri_Dmg:0.#} · 약확 {d.Wek:0.#} · 약피 {d.Wek_Dmg:0.#}";
    }
    // `:세트=복수자` (마지막 인자) — 먼저 그 영웅의 4부위 세트를 바꾼 뒤 기준을 잡는다(세트 A vs B를 같은 약확에서 비교할 때).
    string setSwap = mp.FirstOrDefault(x => x.StartsWith("세트="))?.Substring(3);
    if (setSwap != null)
    {
        var rOrig = SiegeOptimizer.EvaluateBuild(cfgM, partyM, sbM.Formation, planM);
        Console.WriteLine($"  세트 교체 전({string.Join("+", heroM.Equipment.GetActiveSets().Select(x => $"{x.SetName}{x.PieceCount}"))}): {rOrig.TotalScore:N0} (사망 {rOrig.Deaths?.Count ?? 0}) · {mp[0]} {rOrig.CharacterResults.FirstOrDefault(c => c.CharacterName == mp[0])?.TotalDamage ?? 0:N0} · {StatLine()}");
        foreach (var e in heroM.Equipment.GetEquipments()) e.SetName = setSwap;
    }
    var r0 = SiegeOptimizer.EvaluateBuild(cfgM, partyM, sbM.Formation, planM);
    // `운` — 매 단계 "치명·약점이 전부 터진 판"(DiagForceCritWeak) 점수도 같이 낸다. 유저는 여러 판 중 최고점을 노리므로
    //   치확·약확을 덜고 치피·공격력을 챙긴다 — 기댓값은 내려가도 최고점은 오르는지 본다.
    bool luckM = args.Contains("운");
    var cfgML = MakeCfg(partyM, null); cfgML.DiagForceCritWeak = true;
    string Luck() => (luckM ? $" · 전부 터진 판 {SiegeOptimizer.EvaluateBuild(cfgML, partyM, sbM.Formation, planM).TotalScore:N0}" : "") + Dist();
    // `표본=K` — 치명·약점을 실제로 추첨한 판을 K번 돌려 분포를 낸다. `판=N`(기본 5) = 하루 도전 횟수 → "N판 중 최고점의 기대치".
    int sampK = int.TryParse(Val("표본="), out var sk0) ? sk0 : 0;
    int triesN = int.TryParse(Val("판="), out var tn0) ? tn0 : 5;
    string Dist()
    {
        if (sampK <= 0) return "";
        var cfgS = MakeCfg(partyM, null);
        var xs = new List<double>();
        for (int i = 1; i <= sampK; i++) { cfgS.CritSampleSeed = i; xs.Add(SiegeOptimizer.EvaluateBuild(cfgS, partyM, sbM.Formation, planM).TotalScore); }
        xs.Sort();
        double emax = 0;   // E[N판 중 최고] = Σ x(i) × [(i/K)^N − ((i−1)/K)^N]
        for (int i = 1; i <= sampK; i++) emax += xs[i - 1] * (Math.Pow((double)i / sampK, triesN) - Math.Pow((double)(i - 1) / sampK, triesN));
        double Q(double q) => xs[Math.Min(sampK - 1, (int)(q * sampK))];
        return $"\n      표본 {sampK}판: 평균 {xs.Average():N0} · 중앙 {Q(0.5):N0} · 하위10% {Q(0.1):N0} · 상위10% {Q(0.9):N0} · 최고 {xs[sampK - 1]:N0} · ★{triesN}판 중 최고 기대 {emax:N0}";
    }
    Console.WriteLine($"═══ 부옵이동 {day} [{teamKey}] {RouteName(route)} — {mp[0]} {st2[0]} → {st2[1]} (같은 스킬 순서 재생, 저장 안 함)");
    Console.WriteLine($"  기준: {r0.TotalScore:N0} (사망 {r0.Deaths?.Count ?? 0}) · {mp[0]} {r0.CharacterResults.FirstOrDefault(c => c.CharacterName == mp[0])?.TotalDamage ?? 0:N0} · {StatLine()}{Luck()}");
    // `:교체` — 티어 이동 대신 칸 자체를 바꾼다(부위마다 출발 스탯 칸을 도착 스탯으로, 티어 유지. 도착 스탯이 이미 있는 부위는 건너뜀).
    if (mp.Length >= 3 && mp[2] == "교체")
    {
        int ren = 0;
        foreach (var e in heroM.Equipment.GetEquipments())
        {
            var from = e.SubSlots.FirstOrDefault(x => x.StatName == st2[0]);
            if (from == null || e.SubSlots.Any(x => x.StatName == st2[1])) continue;
            from.StatName = st2[1]; ren++;
            var rr = SiegeOptimizer.EvaluateBuild(cfgM, partyM, sbM.Formation, planM);
            Console.WriteLine($"  {ren}부위 교체: {rr.TotalScore:N0} ({rr.TotalScore - r0.TotalScore:+#,0;-#,0}, 사망 {rr.Deaths?.Count ?? 0}) · {mp[0]} {rr.CharacterResults.FirstOrDefault(c => c.CharacterName == mp[0])?.TotalDamage ?? 0:N0} · {StatLine()}");
        }
        if (ren == 0) Console.WriteLine("  바꿀 칸 없음");
        return;
    }
    for (int k = 1; k <= mvN; k++)
    {
        bool moved = false;
        foreach (var e in heroM.Equipment.GetEquipments())
        {
            var from = e.SubSlots.FirstOrDefault(x => x.StatName == st2[0] && x.Tier > 1);
            var to = e.SubSlots.FirstOrDefault(x => x.StatName == st2[1] && x.Tier < 6);
            if (from == null || to == null) continue;
            from.Tier--; to.Tier++; moved = true; break;
        }
        if (!moved) { Console.WriteLine($"  {k}티어째: 옮길 칸 없음(출발 스탯 2티어 이상·도착 스탯 6티어 미만인 부위가 없음)"); break; }
        var rk = SiegeOptimizer.EvaluateBuild(cfgM, partyM, sbM.Formation, planM);
        Console.WriteLine($"  {k}티어 이동: {rk.TotalScore:N0} ({rk.TotalScore - r0.TotalScore:+#,0;-#,0}, 사망 {rk.Deaths?.Count ?? 0}) · {mp[0]} {rk.CharacterResults.FirstOrDefault(c => c.CharacterName == mp[0])?.TotalDamage ?? 0:N0} · {StatLine()}{Luck()}");
    }
    return;
}

// ── 단계: 다시 탐색하지 않고, 저장된 빌드에 탐색의 "순서 편집+생존 보강" 단계만 돌린다 (SiegeOptimizer.RunEditSurvival) ──
//   이미 찾아 둔 빌드를 새로 생긴 후처리 단계로 손볼 때. 정석·고점 저장 빌드를 각각 처리하고(`정석`이면 정석만),
// ── 상한: 저장된 빌드가 유저 최고점에 못 미칠 때 "어디서 더 나올 수 있는가"를 잰다 (저장 안 함) ──
//   ① 같은 스킬 순서 재생: 기준 / 치명·약점 항상 발동(운 상한) / 불사(생존 제약 없음) / 둘 다
//   ② 같은 장비로 스킬 순서만 다시 탐색: 쿨 여유(초)를 0, -2, -4 … 로 줘 가며 — 스킬턴 격자(4턴)에 몇 초 차이로 걸려
//      주력기가 한 번 덜 들어가는 구조인지 본다. `상한=0,-2,-4,-8`로 여유 목록 지정, `불사`를 붙이면 ②도 불사로.
// ── 벗기기=아일린:방어구1[+방어구2+무기1+무기2+장신구][,영웅:부위…]: 저장된 빌드에서 장비 부위를 빼고 같은 스킬 순서로 재생 (저장 안 함) ──
//   "일부러 빨리 죽게 만든다" 같은 수가 시뮬에서도 이득인지 확인용. 실제 점수(누적 딜)와 랭크 점수(사망 페널티 포함)를 같이 낸다.
string stripArg = Val("벗기기=");
if (stripArg != null)
{
    var sbS = SiegeBuildStore.Load(PathFor(route));
    if (sbS == null) { Console.WriteLine("저장된 빌드 없음"); return; }
    string DS(SiegeBattleResult r) => r.Deaths == null || r.Deaths.Count == 0 ? "사망 0" : $"사망 {r.Deaths.Count} (" + string.Join(", ", r.Deaths.Select(d => $"T{d.Turn} {d.AllyName}←{d.Cause} · 남은 스킬턴 {d.AllySkillTurnsLeft}")) + ")";
    void Show(string title, SiegeBattleResult r)
    {
        Console.WriteLine($"▷ {title}: {r.TotalScore:N0} (랭크 {r.RankScore:N0}) · {DS(r)}");
        Console.WriteLine("    기여: " + string.Join(" / ", r.CharacterResults.OrderByDescending(x => x.TotalDamage).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}")));
        Console.WriteLine("    시전: " + string.Join(" | ", r.TurnLogs.Where(l => l.IsAlly && l.SkillName == "쿨").Select(l => $"T{l.Turn} {l.ActorName} {(l.Description ?? "").Split(" 시전")[0]}")));
        foreach (var l in r.TurnLogs.Where(l => ((l.Description ?? "") + (l.SkillName ?? "")).Contains("부활") || (l.SkillName ?? "").Contains("발동")))
            Console.WriteLine($"    T{l.Turn} [{(l.IsAlly ? "아군" : "적")}] {l.ActorName} · {l.SkillName}: {l.Description}");
        foreach (var g in r.TurnLogs.Where(l => l.IsAlly && l.ActorName == "라이언" && l.SkillName == "광풍참").GroupBy(l => l.Turn))
            Console.WriteLine($"    T{g.Key} 광풍참: " + string.Join(" / ", g.Select(l => (l.Description ?? "").Split("→ ").Last())));
    }
    Console.WriteLine($"═══ 벗기기 {day} [{teamKey}] {profile} · {RouteName(route)} (저장 안 함)");
    {
        var pt = SiegeBuildStore.ToParty(sbS); var pl = SiegeBuildStore.ToPlan(sbS, pt);
        Show("기준", SiegeOptimizer.EvaluateBuild(MakeCfg(pt, null), pt, sbS.Formation, pl));
    }
    foreach (string variant in stripArg.Split('/', StringSplitOptions.RemoveEmptyEntries))
    {
        var pt = SiegeBuildStore.ToParty(sbS); var pl = SiegeBuildStore.ToPlan(sbS, pt);
        foreach (string item in variant.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = item.Split(':'); var h = pt.First(x => x.Character.Name == kv[0]);
            foreach (string part in kv[1].Split('+'))
                switch (part)
                {
                    case "방어구1": h.Equipment.Armor1 = null; break;
                    case "방어구2": h.Equipment.Armor2 = null; break;
                    case "무기1": h.Equipment.Weapon1 = null; break;
                    case "무기2": h.Equipment.Weapon2 = null; break;
                    case "장신구": h.Equipment.Accessory = null; break;
                    default: throw new ArgumentException($"부위 없음: {part}");
                }
        }
        Show(variant + " 제거", SiegeOptimizer.EvaluateBuild(MakeCfg(pt, null), pt, sbS.Formation, pl));
    }
    return;
}

// ── 강제사망=아일린:2/아일린:6/…: 저장된 빌드에서 지정 턴에 그 영웅이 치명 판정을 받는다고 놓고 (저장 안 함) ──
//   ① 같은 스킬 순서 재생 ② 같은 장비로 스킬 순서만 재탐색. `불사`를 붙이면 그 외 피해는 받지 않는 조건.
string lethalArg = Val("강제사망=");
if (lethalArg != null)
{
    var sbL = SiegeBuildStore.Load(PathFor(route));
    if (sbL == null) { Console.WriteLine("저장된 빌드 없음"); return; }
    bool immL = args.Contains("불사");
    string DSL(SiegeBattleResult r) => r.Deaths == null || r.Deaths.Count == 0 ? "사망 0" : $"사망 {r.Deaths.Count} (" + string.Join(", ", r.Deaths.Select(d => $"T{d.Turn} {d.AllyName}←{d.Cause} · 남은 스킬턴 {d.AllySkillTurnsLeft}")) + ")";
    void ShowL(string title, SiegeBattleResult r, double baseScore)
    {
        Console.WriteLine($"▷ {title}: {r.TotalScore:N0} ({r.TotalScore - baseScore:+#,0;-#,0}) · {DSL(r)}");
        Console.WriteLine("    기여: " + string.Join(" / ", r.CharacterResults.OrderByDescending(x => x.TotalDamage).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}")));
        Console.WriteLine("    시전: " + string.Join(" | ", r.TurnLogs.Where(l => l.IsAlly && l.SkillName == "쿨").Select(l => $"T{l.Turn} {l.ActorName} {(l.Description ?? "").Split(" 시전")[0]}")));
        foreach (var l in r.TurnLogs.Where(l => ((l.Description ?? "") + (l.SkillName ?? "")).Contains("부활") || (l.SkillName ?? "").Contains("강제 치명")))
            Console.WriteLine($"    T{l.Turn} {l.ActorName} · {l.SkillName}: {l.Description}");
        foreach (var g in r.TurnLogs.Where(l => l.IsAlly && l.ActorName == "라이언" && l.SkillName == "광풍참").GroupBy(l => l.Turn))
            Console.WriteLine($"    T{g.Key} 광풍참: " + string.Join(" / ", g.Select(l => (l.Description ?? "").Split("→ ").Last())));
    }
    SiegeOptimizerConfig CfgL(List<BattleCharacter> pt, List<(string, int)> lethal, List<RotationDecision> seed)
    {
        var c = MakeCfg(pt, seed != null ? new List<List<RotationDecision>> { seed } : null);
        c.DiagAlliesImmortal = immL || immortalSearch; c.DiagForceLethal = lethal;
        return c;
    }
    Console.WriteLine($"═══ 강제사망 {day} [{teamKey}] {profile} · {RouteName(route)}{(immL ? " · 불사" : "")} (저장 안 함)");
    double baseL;
    {
        var pt = SiegeBuildStore.ToParty(sbL); var pl = SiegeBuildStore.ToPlan(sbL, pt);
        var r0 = SiegeOptimizer.EvaluateBuild(CfgL(pt, null, null), pt, sbL.Formation, pl);
        baseL = r0.TotalScore; ShowL("기준", r0, baseL);
    }
    foreach (string variant in lethalArg.Split('/', StringSplitOptions.RemoveEmptyEntries))
    {
        var lethal = variant.Split(',').Select(x => x.Split(':')).Select(x => (x[0], int.Parse(x[1]))).ToList();
        var pt = SiegeBuildStore.ToParty(sbL); var pl = SiegeBuildStore.ToPlan(sbL, pt);
        ShowL($"{variant} · 같은 순서", SiegeOptimizer.EvaluateBuild(CfgL(pt, lethal, null), pt, sbL.Formation, pl), baseL);
        if (args.Contains("재탐색"))
        {
            var c = CfgL(pt, lethal, pl);
            c.AutoEquip = false; c.SearchExclusiveWeapon = false; c.CoordinateAscentGear = false; c.EnableSurvivalRings = false;
            c.SearchAggressiveSurvival = false; c.SearchEditSurvival = false; c.SearchAtkRank = false; c.SearchActionOrder = false; c.SearchSpeedLead = false;
            c.ForcedFormation = sbL.Formation; c.ForcedBackRow = pt.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList();
            var o = new SiegeOptimizer().Optimize(c);
            ShowL($"{variant} · 순서 재탐색", o.BestResult, baseL);
        }
    }
    return;
}

// ── 수령비교=세인>샤오/세인>파이/…: 저장된 빌드에서 「공격력이 가장 높은 아군」 버프 수령 순위만 강제해 비교 (저장 안 함) ──
//   ① 같은 스킬 순서 재생 ② `재탐색`을 붙이면 같은 장비로 스킬 순서만 다시 탐색(수령자에 맞는 순서에서의 값).
//   장비로 그 순위를 실제로 만들 수 있는지는 보지 않는다 — "누가 받는 게 더 센가"만 잰다.
string recvArg = Val("수령비교=");
if (recvArg != null)
{
    var sbV = SiegeBuildStore.Load(PathFor(route));
    if (sbV == null) { Console.WriteLine("저장된 빌드 없음"); return; }
    void ShowV(string title, SiegeBattleResult r, double baseScore)
    {
        Console.WriteLine($"▷ {title}: {r.TotalScore:N0} ({r.TotalScore - baseScore:+#,0;-#,0}) · 사망 {r.Deaths?.Count ?? 0}");
        Console.WriteLine("    기여: " + string.Join(" / ", r.CharacterResults.OrderByDescending(x => x.TotalDamage).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}")));
        Console.WriteLine("    시전: " + string.Join(" | ", r.TurnLogs.Where(l => l.IsAlly && l.SkillName == "쿨").Select(l => $"T{l.Turn} {l.ActorName} {(l.Description ?? "").Split(" 시전")[0]}")));
    }
    SiegeOptimizerConfig CfgV(List<BattleCharacter> pt, string order, List<RotationDecision> seed)
    {
        var c = MakeCfg(pt, seed != null ? new List<List<RotationDecision>> { seed } : null);
        if (order != null) c.HighestAtkAllyOrder = order.Split('>').Select(n => pt.FindIndex(p => p.Character.Name == n)).ToList();
        return c;
    }
    Console.WriteLine($"═══ 수령비교 {day} [{teamKey}] {profile} · {RouteName(route)} (저장 안 함)");
    double baseV;
    {
        var pt = SiegeBuildStore.ToParty(sbV); var pl = SiegeBuildStore.ToPlan(sbV, pt);
        var r0 = SiegeOptimizer.EvaluateBuild(CfgV(pt, null, null), pt, sbV.Formation, pl);
        baseV = r0.TotalScore; ShowV("기준(강제 없음)", r0, baseV);
    }
    foreach (string order in recvArg.Split('/', StringSplitOptions.RemoveEmptyEntries))
    {
        var pt = SiegeBuildStore.ToParty(sbV); var pl = SiegeBuildStore.ToPlan(sbV, pt);
        ShowV($"수령 {order} · 같은 순서", SiegeOptimizer.EvaluateBuild(CfgV(pt, order, null), pt, sbV.Formation, pl), baseV);
        if (args.Contains("재탐색"))
        {
            var c = CfgV(pt, order, pl);
            c.AutoEquip = false; c.SearchExclusiveWeapon = false; c.CoordinateAscentGear = false; c.EnableSurvivalRings = false;
            c.SearchAggressiveSurvival = false; c.SearchEditSurvival = false; c.SearchAtkRank = false; c.SearchActionOrder = false; c.SearchSpeedLead = false;
            c.ForcedFormation = sbV.Formation; c.ForcedBackRow = pt.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList();
            var o = new SiegeOptimizer().Optimize(c);
            ShowV($"수령 {order} · 순서 재탐색", o.BestResult, baseV);
            // `저장` (+ 프로필=) — 다시 찾은 순서를 이 실험 프로필의 저장 빌드로 남긴다(표본로그 등 다른 진단에 쓰려고). 정식 프로필에는 쓰지 않는다.
            if (args.Contains("저장") && profTag != null && o.BestRotationPlan != null)
            {
                var nbV = SiegeBuildStore.Capture(o.BestParty, o.BestFormation, o.BestBackRow, o.BestRotationPlan);
                nbV.Day = day; nbV.Profile = profile; nbV.Route = RouteName(route);
                nbV.Score = Math.Round(o.BestScore); nbV.RankScore = Math.Round(o.BestRankScore); nbV.Deaths = o.BestResult?.Deaths?.Count ?? 0;
                nbV.InGameBuffTargeting = ingame; nbV.EngineHash = EngineHash(); nbV.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                nbV.StartOrder = sbV.StartOrder; nbV.Pet = sbV.Pet; nbV.TargetScore = sbV.TargetScore;
                nbV.Log = new List<string> { $"[실험] 수령 {order} 강제 · 순서 재탐색" };
                SiegeBuildStore.Save(PathFor(route), nbV);
                Console.WriteLine($"    [저장] {PathFor(route)}");
            }
        }
    }
    return;
}

string ceilArg = args.FirstOrDefault(a => a == "상한" || a.StartsWith("상한="));
if (ceilArg != null)
{
    var sbC = SiegeBuildStore.Load(PathFor(route));
    if (sbC == null) { Console.WriteLine("저장된 빌드 없음"); return; }
    var margins = (ceilArg.Length > 3 ? ceilArg.Substring(3) : "0,-2,-4,-8").Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToList();
    bool imm = args.Contains("불사");
    Console.WriteLine($"═══ 상한 {day} [{teamKey}] {RouteName(route)} (저장 안 함)");
    SiegeBattleResult Rep(bool luck, bool immortal)
    {
        var pt = SiegeBuildStore.ToParty(sbC); var pl = SiegeBuildStore.ToPlan(sbC, pt);
        var c = MakeCfg(pt, null); c.DiagForceCritWeak = luck; c.DiagAlliesImmortal = immortal;
        return SiegeOptimizer.EvaluateBuild(c, pt, sbC.Formation, pl);
    }
    string Casts(SiegeBattleResult r) => string.Join(" · ", r.TurnLogs.Where(l => l.IsAlly && l.SkillName == "쿨")
        .GroupBy(l => l.ActorName + " " + (l.Description ?? "").Split(" 시전")[0]).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
        .Select(g => $"{g.Key}×{g.Count()}"));
    string Shares(SiegeBattleResult r) => string.Join(" / ", r.CharacterResults.OrderByDescending(x => x.TotalDamage).Take(3).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}"));
    var r00 = Rep(false, false);
    Console.WriteLine("① 같은 스킬 순서 재생");
    foreach (var (nm, lk, im) in new[] { ("기준", false, false), ("치명·약점 항상 발동", true, false), ("불사", false, true), ("치명·약점 항상 + 불사", true, true) })
    {
        var r = nm == "기준" ? r00 : Rep(lk, im);
        Console.WriteLine($"  {nm}: {r.TotalScore:N0} ({r.TotalScore - r00.TotalScore:+#,0;-#,0}, 사망 {r.Deaths?.Count ?? 0}) · {Shares(r)}");
    }
    Console.WriteLine($"  시전: {Casts(r00)}");
    // `순서=라이언1,풍연1,비스킷1,아일린1,…` — 손으로 적은 스킬 순서를 같은 장비로 재생(영웅+스킬 번호, 스킬턴 순). 탐색이 놓친 순서 확인용.
    string orderArg = Val("순서=");
    if (orderArg != null)
    {
        var pt = SiegeBuildStore.ToParty(sbC);
        var hand = orderArg.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(t =>
        {
            string nm = t.TrimEnd('1', '2'); int idx = pt.FindIndex(x => x.Character.Name == nm);
            if (idx < 0) throw new ArgumentException($"영웅 없음: {t}");
            return new RotationDecision { HeroIndex = idx, Skill = t.EndsWith("2") ? SkillType.Skill2 : SkillType.Skill1 };
        }).ToList();
        foreach (double mg in margins)
        {
            var c = MakeCfg(pt, null); c.AllyCooldownMargin = mg; c.DiagAlliesImmortal = imm;
            var r = SiegeOptimizer.EvaluateBuild(c, pt, sbC.Formation, hand);
            Console.WriteLine($"③ 손 순서 (쿨 여유 {mg:+0.#;-0.#;0}초): {r.TotalScore:N0} ({r.TotalScore - r00.TotalScore:+#,0;-#,0}, 사망 {r.Deaths?.Count ?? 0}) · {Shares(r)}");
            Console.WriteLine($"      시전: {Casts(r)}");
            foreach (var l in r.TurnLogs.Where(l => l.IsAlly && l.SkillName == "쿨"))
                Console.Write($" T{l.Turn} {l.ActorName} {(l.Description ?? "").Split(" 시전")[0]} |");
            Console.WriteLine();
            foreach (var dth in r.Deaths ?? new()) Console.WriteLine($"      사망: T{dth.Turn} {dth.AllyName} ({dth.Cause})");
        }
        return;
    }
    Console.WriteLine($"② 같은 장비·스킬 순서만 재탐색 (쿨 여유별{(imm ? ", 불사" : "")})");
    foreach (double mg in margins)
    {
        var pt = SiegeBuildStore.ToParty(sbC); var pl = SiegeBuildStore.ToPlan(sbC, pt);
        var c = MakeCfg(pt, new List<List<RotationDecision>> { pl });
        c.AutoEquip = false; c.SearchExclusiveWeapon = false; c.CoordinateAscentGear = false; c.EnableSurvivalRings = false;
        c.SearchAggressiveSurvival = false; c.SearchEditSurvival = false; c.SearchAtkRank = false; c.SearchActionOrder = false; c.SearchSpeedLead = false;
        c.ForcedFormation = sbC.Formation; c.ForcedBackRow = pt.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList();
        c.AllyCooldownMargin = mg; c.DiagAlliesImmortal = imm;
        var swC = System.Diagnostics.Stopwatch.StartNew();
        var same = SiegeOptimizer.EvaluateBuild(c, pt, sbC.Formation, pl);
        var o = new SiegeOptimizer().Optimize(c);
        var br = o.BestResult;
        Console.WriteLine($"  쿨 여유 {mg:+0.#;-0.#;0}초: 같은 순서 {same.TotalScore:N0} → 재탐색 {br.TotalScore:N0} (사망 {br.Deaths?.Count ?? 0}) · {Shares(br)} · {swC.Elapsed.TotalMinutes:F1}분");
        Console.WriteLine($"      시전: {Casts(br)}");
        if (o.BestRotationPlan != null)
            Console.WriteLine("      순서: " + string.Join(" ", o.BestRotationPlan.Select(d => SiegeCounterfactual.CastName(d, o.BestParty))));
    }
    return;
}

// ── 구조고정: 저장된 빌드의 진형·후열·스킬 순서를 그대로 두고 장비만 처음부터 다시 탐색한다 (진단) ──
//   "이 구조에서 탐색기 장비가 손으로 맞춘 장비를 이기는가"를 잰다. 장비 평가 로테(GearEval*)도 저장된 순서로 준다.
//   결과는 `_구조` 프로필에 따로 저장한다(저장된 빌드는 그대로).
if (args.Contains("구조고정"))
{
    var sbG = SiegeBuildStore.Load(PathFor(route));
    if (sbG == null) { Console.WriteLine($"저장된 빌드 없음 ({PathFor(route)})"); return; }
    var ptG = SiegeBuildStore.ToParty(sbG); var plG = SiegeBuildStore.ToPlan(sbG, ptG);
    var beforeG = SiegeOptimizer.EvaluateBuild(MakeCfg(ptG, null), ptG, sbG.Formation, plG);
    // 진형=/후열= 을 주면 저장된 구조 대신 그 진형·후열로 고정한다(저장된 순서는 씨앗·장비 평가 로테로만 쓴다).
    string formG = formationArg ?? sbG.Formation;
    var backG = backArg ?? ptG.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList();
    string tagG = Val("구조태그=") ?? "구조";
    string TopG(SiegeBattleResult r) => string.Join(" / ", r.CharacterResults.OrderByDescending(x => x.TotalDamage).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}"));
    string HpG(SiegeBattleResult r) => string.Join(" / ", r.CharacterResults.Select(c => $"{c.CharacterName} {(c.Died ? "사망" : $"{c.MinHpPct:F0}%")}{(c.LethalSaves > 0 ? $"(넘김 {c.LethalSaves})" : "")}"));
    Console.WriteLine($"═══ 구조 고정·장비 재탐색 {day} [{teamKey}] {profile} · {formG} 후열 {string.Join(",", backG)} (저장된 구조: {sbG.Formation})");
    Console.WriteLine($"  저장된 장비: {beforeG.TotalScore:N0} (사망 {beforeG.Deaths?.Count ?? 0}) · {TopG(beforeG)}");
    Console.WriteLine($"    최저 HP: {HpG(beforeG)}");
    var teamG = ptG.Select(x => Hero(x.Character.Name)).ToList();
    var planG = SiegeBuildStore.ToPlan(sbG, teamG);
    var cG = MakeCfg(teamG, new List<List<RotationDecision>> { planG });
    cG.ForcedFormation = formG; cG.ForcedBackRow = backG;
    cG.GearEvalRotation = planG; cG.GearEvalFormation = formG; cG.GearEvalBackRow = backG;
    if (args.Contains("로테고정")) { cG.PolishRotation = false; cG.SearchAggressiveSurvival = false; cG.SearchEditSurvival = false; cG.SearchAtkRank = false; cG.SearchActionOrder = false; cG.SearchSpeedLead = false; }
    cG.OnStage = (nm, r) => Console.WriteLine($"    · {nm}: {r.BestScore:N0} (사망 {r.BestResult?.Deaths?.Count ?? 0})");
    var swG = System.Diagnostics.Stopwatch.StartNew();
    var oG = new SiegeOptimizer().Optimize(cG);
    var same = SiegeOptimizer.EvaluateBuild(MakeCfg(oG.BestParty, null), oG.BestParty, oG.BestFormation, SiegeBuildStore.ToPlan(sbG, oG.BestParty));
    Console.WriteLine($"  탐색 장비 + 탐색 순서: {oG.BestScore:N0} (사망 {oG.BestResult?.Deaths?.Count ?? 0}) · {TopG(oG.BestResult)} · {swG.Elapsed.TotalMinutes:F1}분");
    Console.WriteLine($"    최저 HP: {HpG(oG.BestResult)}");
    Console.WriteLine($"  탐색 장비 + 저장된 순서: {same.TotalScore:N0} (사망 {same.Deaths?.Count ?? 0}) · {TopG(same)}");
    if (oG.BestRotationPlan != null) Console.WriteLine("    순서: " + string.Join(" ", oG.BestRotationPlan.Select(d => SiegeCounterfactual.CastName(d, oG.BestParty))));
    foreach (var h in oG.BestParty)
        Console.WriteLine($"    [{h.Character.Name}] {string.Join("+", h.Equipment.GetActiveSets().Select(x => $"{x.SetName}{x.PieceCount}"))} · 장신구 {h.Equipment?.Accessory?.RingName ?? h.Equipment?.Accessory?.MainOption}/{h.Equipment?.Accessory?.SubOption}");
    var nbG = SiegeBuildStore.Capture(oG.BestParty, oG.BestFormation, oG.BestBackRow, oG.BestRotationPlan);
    nbG.Day = day; nbG.Profile = profile + "_" + tagG; nbG.Route = RouteName(route);
    nbG.Score = Math.Round(oG.BestScore); nbG.RankScore = Math.Round(oG.BestRankScore); nbG.Deaths = oG.BestResult?.Deaths?.Count ?? 0;
    nbG.InGameBuffTargeting = ingame; nbG.EngineHash = engineHash; nbG.GitCommit = gitHead; nbG.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    nbG.StartOrder = sbG.StartOrder; nbG.SearchMinutes = Math.Round(swG.Elapsed.TotalMinutes, 1);
    nbG.Pet = sbG.Pet ?? new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = PETPOT };
    nbG.TargetScore = sbG.TargetScore; nbG.Log = oG.GearLog.ToList();
    string gpath = System.IO.Path.Combine(outDir, $"build_{day}_{profile}_{tagG}{(route == SiegeSearchRoute.Standard ? "_정석" : "")}_{teamKey}.json");
    SiegeBuildStore.Save(gpath, nbG);
    Console.WriteLine($"  [저장] {gpath}");
    return;
}

// ── 교차: 같은 편성의 다른 빌드들(저장된 빌드 + 시도 기록)에서 영웅별 장비 묶음(장비 4부위·장신구·전용장비)을 가져와 끼워 본다 ──
//   탐색은 출발마다 다른 국소 최적에 멈춘다 — 한 출발이 찾은 레이첼 장비가 다른 출발의 구조에서 더 잘 맞는 일이 흔하다.
//   저장된 빌드의 진형·후열·스킬 순서는 그대로 두고, 영웅 한 명씩 풀의 묶음으로 바꿔 가장 많이 오르는 것을 채택 → 더 안 오를 때까지.
//   풀: results/siege 의 같은 요일·같은 기본 프로필·같은 편성 파일 전부. 이름에 "유저"·"hyb"가 든 것(영상에서 온 빌드)은 뺀다 — `풀=전부`면 포함(진단).
//       `풀=자기`면 이 프로필의 저장 빌드·시도 기록만. `쌍끔`이면 두 명 동시 교체 생략. `교차최소=점수`로 채택 최소 이득(기본 0.1%).
//   결과는 `_교차` 프로필에 따로 저장한다. 이어서 `프로필=<…>_교차 이어가기`로 로테·순서 단계를 다시 돌린다.
//   고점 탐색(출발 순서 탐색)이 끝나면 `풀=자기`로 자동 실행된다(`교차끔`으로 생략).
(SiegeSavedBuild Build, double Total, double Rank, int Deaths, int Swaps) CrossBuild(SiegeSavedBuild sbX, string poolMode, bool pairs)
{
    string profBase = profTag != null ? profile.Replace("_" + profTag, "") : profile;
    bool poolAll = poolMode == "전부";
    bool poolSelf = poolMode == "자기";   // 이 프로필의 저장 빌드·시도 기록만 (다른 실험 프로필 제외)
    var selfFiles = new HashSet<string> { $"build_{day}_{profile}_{teamKey}.json", $"build_{day}_{profile}_정석_{teamKey}.json", $"trials_{day}_{profile}_{teamKey}.jsonl" };
    bool CleanX(string f) => poolSelf ? selfFiles.Contains(f) : poolAll || !(f.Contains("유저") || f.Contains("hyb"));
    var poolX = new List<SiegeSavedBuild>();
    int nFiles = 0;
    foreach (var f in System.IO.Directory.GetFiles(outDir, $"build_{day}_{profBase}*_{teamKey}.json").Where(f => CleanX(System.IO.Path.GetFileName(f))))
    { var b = SiegeBuildStore.Load(f); if (b != null) { poolX.Add(b); nFiles++; } }
    foreach (var f in System.IO.Directory.GetFiles(outDir, $"trials_{day}_{profBase}*_{teamKey}.jsonl").Where(f => CleanX(System.IO.Path.GetFileName(f))))
    { poolX.AddRange(SiegeTrialStore.Load(f).Where(t => t.Build != null).Select(t => t.Build)); nFiles++; }
    string KeyX(SiegeSavedBuild.HeroDto h) => System.Text.Json.JsonSerializer.Serialize(new { h.Gear, h.Accessory, h.Exclusive });
    var loadX = new Dictionary<string, Dictionary<string, SiegeSavedBuild.HeroDto>>();
    foreach (var b in poolX)
        foreach (var h in b.Heroes ?? new())
        {
            if (h.Gear == null || h.Gear.Count != 4) continue;
            if (!loadX.TryGetValue(h.Name, out var d)) loadX[h.Name] = d = new();
            d[KeyX(h)] = h;
        }
    (double Total, double Rank, int Deaths) EvX(SiegeSavedBuild b)
    {
        var pt = SiegeBuildStore.ToParty(b); var pl = SiegeBuildStore.ToPlan(b, pt);
        var r = SiegeOptimizer.EvaluateBuild(MakeCfg(pt, null), pt, b.Formation, pl);
        return (r.TotalScore, r.RankScore, r.Deaths?.Count ?? 0);
    }
    var curX = System.Text.Json.JsonSerializer.Deserialize<SiegeSavedBuild>(System.Text.Json.JsonSerializer.Serialize(sbX));
    var csX = EvX(curX);
    Console.WriteLine($"[교차] {day} [{teamKey}] {profile} · {curX.Formation} 후열 {string.Join(",", curX.BackRow)}");
    Console.WriteLine($"  풀: 파일 {nFiles}개 · 빌드 {poolX.Count:N0}개 · 영웅별 묶음 " + string.Join(" / ", curX.Heroes.Select(h => $"{h.Name} {(loadX.TryGetValue(h.Name, out var d) ? d.Count : 0)}")));
    Console.WriteLine($"  출발: {csX.Total:N0} (랭크 {csX.Rank:N0}, 사망 {csX.Deaths})");
    var swX = System.Diagnostics.Stopwatch.StartNew(); int evalsX = 0; var takenX = new List<string>();
    string LoStr(SiegeSavedBuild.HeroDto lo) => $"{string.Join("+", lo.Gear.GroupBy(g => g.Set).Select(g => $"{g.Key}{g.Count()}"))} · 장신구 {lo.Accessory?.Ring ?? lo.Accessory?.Main}/{lo.Accessory?.Sub}";
    void SetLo(SiegeSavedBuild.HeroDto h, SiegeSavedBuild.HeroDto lo) => (h.Gear, h.Accessory, h.Exclusive) = (lo.Gear, lo.Accessory, lo.Exclusive);
    // 채택 최소 이득(기본 점수의 0.1%) — 몇 천 점을 얻자고 생존 여유를 파는 교체(예: 비스킷에 공격 장비 +5천, 최저 HP 94%→6%)를 막는다.
    double minGainX = double.TryParse(Val("교차최소="), out var mgx) ? mgx : csX.Total * 0.001;
    // (가) 한 명씩 교체 — 가장 많이 오르는 것을 채택, 더 안 오를 때까지
    bool SinglePass()
    {
        bool any = false;
        for (int pass = 0; pass < 30; pass++)
        {
            SiegeSavedBuild.HeroDto bestH = null, bestLo = null; var bs = csX;
            foreach (var h in curX.Heroes)
            {
                if (!loadX.TryGetValue(h.Name, out var d)) continue;
                string ck = KeyX(h);
                var keep = new SiegeSavedBuild.HeroDto { Gear = h.Gear, Accessory = h.Accessory, Exclusive = h.Exclusive };
                foreach (var kv in d)
                {
                    if (kv.Key == ck) continue;
                    SetLo(h, kv.Value);
                    var e = EvX(curX); evalsX++;
                    if (SiegeOptimizer.IsBetterBuild(e.Total, e.Rank, bs.Total, bs.Rank)) { bs = e; bestH = h; bestLo = kv.Value; }
                }
                SetLo(h, keep);
            }
            if (bestH == null || bs.Rank - csX.Rank < minGainX) break;
            SetLo(bestH, bestLo);
            Console.WriteLine($"    · {bestH.Name} 교체: {csX.Total:N0} → {bs.Total:N0} (사망 {bs.Deaths}) · {LoStr(bestLo)} · {swX.Elapsed.TotalMinutes:F1}분");
            takenX.Add(bestH.Name); csX = bs; any = true;
        }
        return any;
    }
    // (나) 구조 교체 — 풀에 있는 다른 진형·후열·자리·스킬 순서를 지금 장비에 입혀 본다
    string StructKey(SiegeSavedBuild b) => b.Formation + "|" + string.Join(",", (b.BackRow ?? new()).OrderBy(x => x)) + "|" + string.Join(",", b.Heroes.OrderBy(h => h.Slot).Select(h => h.Name))
        + "|" + string.Join(",", (b.Rotation ?? new()).Select(r => r.Hold ? "-" : r.Hero + ":" + r.Skill));
    var structX = poolX.Where(b => b.Heroes != null && b.Heroes.Count == curX.Heroes.Count && b.Rotation != null && b.Rotation.Count > 0
            && b.Heroes.All(h => curX.Heroes.Any(c => c.Name == h.Name)))
        .GroupBy(StructKey).Select(g => g.First()).ToList();
    void SetStruct(SiegeSavedBuild src)
    {
        curX.Formation = src.Formation; curX.BackRow = new List<string>(src.BackRow ?? new());
        foreach (var h in curX.Heroes) { var sh = src.Heroes.First(x => x.Name == h.Name); h.Slot = sh.Slot; h.Back = sh.Back; }
        curX.Rotation = src.Rotation.Select(r => new SiegeSavedBuild.StepDto { Hero = r.Hero, Skill = r.Skill, Hold = r.Hold }).ToList();
    }
    bool StructPass()
    {
        var keep = System.Text.Json.JsonSerializer.Deserialize<SiegeSavedBuild>(System.Text.Json.JsonSerializer.Serialize(curX));
        string ck = StructKey(curX); SiegeSavedBuild bestS = null; var bs = csX;
        foreach (var st in structX)
        {
            if (StructKey(st) == ck) continue;
            SetStruct(st);
            var e = EvX(curX); evalsX++;
            if (SiegeOptimizer.IsBetterBuild(e.Total, e.Rank, bs.Total, bs.Rank)) { bs = e; bestS = st; }
        }
        SetStruct(keep);
        if (bestS == null || bs.Rank - csX.Rank < minGainX) return false;
        SetStruct(bestS);
        Console.WriteLine($"    · 구조 교체: {csX.Total:N0} → {bs.Total:N0} (사망 {bs.Deaths}) · {curX.Formation} 후열 {string.Join(",", curX.BackRow)} · 순서 {string.Join(",", curX.Heroes.OrderBy(h => h.Slot).Select(h => h.Name))} · {swX.Elapsed.TotalMinutes:F1}분");
        takenX.Add("구조"); csX = bs; return true;
    }
    // (다) 두 명 동시 교체 — 한 명씩으로는 안 오르는데 둘을 같이 바꿔야 오르는 조합(공격력 순위·생존이 얽힌 경우)
    bool PairPass()
    {
        SiegeSavedBuild.HeroDto b1 = null, l1 = null, b2 = null, l2 = null; var bs = csX;
        for (int i = 0; i < curX.Heroes.Count; i++)
            for (int j = i + 1; j < curX.Heroes.Count; j++)
            {
                var h1 = curX.Heroes[i]; var h2 = curX.Heroes[j];
                if (!loadX.TryGetValue(h1.Name, out var d1) || !loadX.TryGetValue(h2.Name, out var d2)) continue;
                string k1 = KeyX(h1), k2 = KeyX(h2);
                var keep1 = new SiegeSavedBuild.HeroDto { Gear = h1.Gear, Accessory = h1.Accessory, Exclusive = h1.Exclusive };
                var keep2 = new SiegeSavedBuild.HeroDto { Gear = h2.Gear, Accessory = h2.Accessory, Exclusive = h2.Exclusive };
                foreach (var kv1 in d1)
                {
                    if (kv1.Key == k1) continue;
                    SetLo(h1, kv1.Value);
                    foreach (var kv2 in d2)
                    {
                        if (kv2.Key == k2) continue;
                        SetLo(h2, kv2.Value);
                        var e = EvX(curX); evalsX++;
                        if (SiegeOptimizer.IsBetterBuild(e.Total, e.Rank, bs.Total, bs.Rank)) { bs = e; b1 = h1; l1 = kv1.Value; b2 = h2; l2 = kv2.Value; }
                    }
                }
                SetLo(h1, keep1); SetLo(h2, keep2);
            }
        if (b1 == null || bs.Rank - csX.Rank < minGainX) return false;
        SetLo(b1, l1); SetLo(b2, l2);
        Console.WriteLine($"    · {b1.Name}+{b2.Name} 동시 교체: {csX.Total:N0} → {bs.Total:N0} (사망 {bs.Deaths}) · {b1.Name} {LoStr(l1)} / {b2.Name} {LoStr(l2)} · {swX.Elapsed.TotalMinutes:F1}분");
        takenX.Add(b1.Name + "+" + b2.Name); csX = bs; return true;
    }
    Console.WriteLine($"  풀의 구조(진형·자리·스킬 순서) {structX.Count:N0}종");
    for (int round = 0; round < 20; round++)
    {
        bool a = SinglePass();
        bool b2 = StructPass();
        if (a || b2) continue;
        if (!pairs || !PairPass()) break;
    }
    Console.WriteLine($"  결과: {csX.Total:N0} (랭크 {csX.Rank:N0}, 사망 {csX.Deaths}) · 교체 {takenX.Count}회({string.Join(",", takenX)}) · 평가 {evalsX:N0}회 · {swX.Elapsed.TotalMinutes:F1}분");
    curX.Score = Math.Round(csX.Total); curX.RankScore = Math.Round(csX.Rank); curX.Deaths = csX.Deaths;
    curX.EngineHash = engineHash; curX.GitCommit = gitHead; curX.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    curX.SearchMinutes = Math.Round(curX.SearchMinutes + swX.Elapsed.TotalMinutes, 1);
    return (curX, csX.Total, csX.Rank, csX.Deaths, takenX.Count);
}
if (args.Contains("교차"))
{
    var sbX0 = SiegeBuildStore.Load(PathFor(route));
    if (sbX0 == null) { Console.WriteLine($"저장된 빌드 없음 ({PathFor(route)})"); return; }
    var xr = CrossBuild(sbX0, Val("풀="), !args.Contains("쌍끔"));
    var curX = xr.Build;
    curX.Profile = profile + "_교차"; curX.History = new(); curX.Stages = new();
    string xpath = System.IO.Path.Combine(outDir, $"build_{day}_{profile}_교차{(route == SiegeSearchRoute.Standard ? "_정석" : "")}_{teamKey}.json");
    SiegeBuildStore.Save(xpath, curX);
    Console.WriteLine($"  [저장] {xpath}");
    return;
}

// ── 표본로그=K: 저장된 빌드를 치명·약점 추첨 시드 1..K로 한 판씩 돌려 판마다 점수·라운드 전환 턴·시전 턴을 찍는다 (진단, 저장 안 함) ──
//   기댓값 점수와 실제 한 판의 차이가 어디서 갈리는지(라운드가 한 턴 늦게 끝나 순서가 밀리는지 등) 볼 때 쓴다.
if (Val("표본로그=") != null)
{
    var sbS = SiegeBuildStore.Load(PathFor(route));
    if (sbS == null) { Console.WriteLine($"저장된 빌드 없음 ({PathFor(route)})"); return; }
    var ptS = SiegeBuildStore.ToParty(sbS); var plS = SiegeBuildStore.ToPlan(sbS, ptS);
    var cS = MakeCfg(ptS, null);
    int nS = int.Parse(Val("표본로그="));
    string Line(SiegeBattleResult r)
    {
        var rounds = r.TurnLogs.Where(l => (l.Description ?? "").Contains("클리어 →")).Select(l => $"T{l.Turn}");
        var casts = r.TurnLogs.Where(l => l.IsAlly && l.SkillName == "쿨")
            .Select(l => $"T{l.Turn} {l.ActorName}·{(l.Description ?? "").Split(" 시전")[0]}");
        return $"{r.TotalScore,12:N0} 사망 {r.Deaths?.Count ?? 0} · 라운드 전환 {string.Join(",", rounds)} · {string.Join(" | ", casts)}";
    }
    Console.WriteLine($"═══ 표본로그 {day} [{teamKey}] {profile} · {nS}판");
    Console.WriteLine($"  기댓값: {Line(SiegeOptimizer.EvaluateBuild(cS, ptS, sbS.Formation, plS))}");
    for (int i = 1; i <= nS; i++)
    {
        cS.CritSampleSeed = i;
        Console.WriteLine($"  시드 {i,3}: {Line(SiegeOptimizer.EvaluateBuild(cS, ptS, sbS.Formation, plS))}");
    }
    return;
}

// ── 시드로그=K: 저장된 빌드를 시뮬 시드(적의 대상 선택·반격·확률 효과 난수) 0..K-1로 한 판씩 돌린다 (진단, 저장 안 함) ──
//   치명·약점은 기댓값 그대로 두고 적 쪽 난수만 바꾼다. 탐색은 평가 시드 수(`평가시드N`, 일요일 외 1)만큼만 보므로,
//   저장된 빌드가 탐색에 쓴 시드 한 판에만 맞춰진 것인지 볼 때 쓴다. 시드 0 = 탐색이 본 판.
if (Val("시드로그=") != null)
{
    var sbZ = SiegeBuildStore.Load(PathFor(route));
    if (sbZ == null) { Console.WriteLine($"저장된 빌드 없음 ({PathFor(route)})"); return; }
    var ptZ = SiegeBuildStore.ToParty(sbZ); var plZ = SiegeBuildStore.ToPlan(sbZ, ptZ);
    var cZ = MakeCfg(ptZ, null);
    int nZ = int.Parse(Val("시드로그="));
    Console.WriteLine($"═══ 시드로그 {day} [{teamKey}] {profile} · {nZ}판");
    var scoresZ = new List<double>(); int deadZ = 0;
    for (int i = 0; i < nZ; i++)
    {
        var r = SiegeOptimizer.EvaluateBuildSeed(cZ, ptZ, sbZ.Formation, plZ, i);
        var rounds = r.TurnLogs.Where(l => (l.Description ?? "").Contains("클리어 →")).Select(l => $"T{l.Turn}");
        var deaths = (r.Deaths ?? new()).Select(d => $"T{d.Turn} {d.AllyName}({d.Cause})");
        var top = r.CharacterResults.OrderByDescending(x => x.TotalDamage).Take(3).Select(x => $"{x.CharacterName} {x.TotalDamage / 10000:N0}만");
        scoresZ.Add(r.TotalScore); if ((r.Deaths?.Count ?? 0) > 0) deadZ++;
        Console.WriteLine($"  시드 {i,3}: {r.TotalScore,12:N0} · 라운드 전환 {string.Join(",", rounds)} · {string.Join(" / ", top)} · 사망 {r.Deaths?.Count ?? 0}{(deaths.Any() ? " — " + string.Join(", ", deaths) : "")}");
    }
    var sortZ = scoresZ.OrderBy(x => x).ToList();
    Console.WriteLine($"  요약: 평균 {scoresZ.Average():N0} · 최저 {sortZ[0]:N0} · 중앙 {sortZ[sortZ.Count / 2]:N0} · 최고 {sortZ[^1]:N0} · 사망 있는 판 {deadZ}/{nZ} · 탐색이 본 판(시드 0) {scoresZ[0]:N0}");
    return;
}

// ── 로테강화: 저장된 빌드의 장비·진형·자리는 그대로 두고 스킬 순서만 넓은 이웃으로 다시 다듬는다 (진단) ──
//   로테 다듬기(PolishPlan)는 한 칸 교체·3칸 이내 맞바꿈만 본다 — 버프→버스트 정렬처럼 여러 칸이 같이 밀려야 하는 수는 못 찾는다.
//   여기서는 (가) 한 칸 교체 (나) 임의 두 칸 맞바꿈 (다) 한 칸을 다른 자리로 옮기기(사이 칸이 한 칸씩 밀림)
//   (라) 새 시전을 끼워 넣고 맨 끝을 버리기 — 를 전부 재서 가장 많이 오르는 수를 적용하고, 멈추면 임의로 2~3수 흔든 뒤 다시 내려간다.
//   `로테강화 [흔들기=30] [시드=1]`. 결과는 `_로테강화` 프로필에 따로 저장한다(저장된 빌드는 그대로).
if (args.Contains("로테강화"))
{
    var sbX = SiegeBuildStore.Load(PathFor(route));
    if (sbX == null) { Console.WriteLine($"저장된 빌드 없음 ({PathFor(route)})"); return; }
    var ptX = SiegeBuildStore.ToParty(sbX); var plX = SiegeBuildStore.ToPlan(sbX, ptX);
    var cX = MakeCfg(ptX, null);
    // `추첨=K` — 치명·약점을 시드 K로 실제 추첨한 한 판에 맞춰 순서를 다듬는다(그 판에서 손으로 맞춰 치면 얼마가 나오는가). 저장 안 함.
    int? drawX = int.TryParse(Val("추첨="), out var dx0) ? dx0 : null;
    cX.CritSampleSeed = drawX;
    int kicks = int.Parse(Val("흔들기=") ?? "30");
    var rngX = new Random(int.Parse(Val("시드=") ?? "1"));
    int evalsX = 0;
    var cacheX = new Dictionary<string, (double T, double R)>();
    string KeyX(List<RotationDecision> p) => string.Join(",", p.Select(d => d.Hold ? "-" : $"{d.HeroIndex}{(d.Skill == SkillType.Skill2 ? 2 : 1)}"));
    (double T, double R) Sc(List<RotationDecision> p)
    {
        string k = KeyX(p);
        if (cacheX.TryGetValue(k, out var v)) return v;
        evalsX++;
        var r = SiegeOptimizer.EvaluateBuild(cX, ptX, sbX.Formation, p);
        return cacheX[k] = (r.TotalScore, r.RankScore);
    }
    bool BetterX((double T, double R) a, (double T, double R) b) => SiegeOptimizer.IsBetterBuild(a.T, a.R, b.T, b.R);
    var choicesX = new List<RotationDecision> { new RotationDecision { Hold = true } };
    for (int h = 0; h < ptX.Count; h++)
        foreach (var sk in new[] { SkillType.Skill1, SkillType.Skill2 })
            choicesX.Add(new RotationDecision { HeroIndex = h, Skill = sk });
    bool SameX(RotationDecision a, RotationDecision b) => a.Hold == b.Hold && (a.Hold || (a.HeroIndex == b.HeroIndex && a.Skill == b.Skill));
    IEnumerable<List<RotationDecision>> Neighbors(List<RotationDecision> p)
    {
        int n = p.Count;
        for (int i = 0; i < n; i++)
            foreach (var c in choicesX)
                if (!SameX(p[i], c)) { var q = new List<RotationDecision>(p); q[i] = c; yield return q; }
        for (int i = 0; i < n; i++)
            for (int j = i + 1; j < n; j++)
                if (!SameX(p[i], p[j])) { var q = new List<RotationDecision>(p); (q[i], q[j]) = (q[j], q[i]); yield return q; }
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                if (j != i && j != i + 1 && j != i - 1) { var q = new List<RotationDecision>(p); var d = q[i]; q.RemoveAt(i); q.Insert(j, d); yield return q; }
        for (int i = 0; i < n; i++)
            foreach (var c in choicesX)
            { var q = new List<RotationDecision>(p); q.Insert(i, c); q.RemoveAt(q.Count - 1); yield return q; }
    }
    (List<RotationDecision> P, (double T, double R) S) Descend(List<RotationDecision> p)
    {
        var cur = Sc(p);
        while (true)
        {
            List<RotationDecision> bestQ = null; var bestS = cur;
            foreach (var q in Neighbors(p)) { var s = Sc(q); if (BetterX(s, bestS)) { bestS = s; bestQ = q; } }
            if (bestQ == null) return (p, cur);
            p = bestQ; cur = bestS;
        }
    }
    string CastsX(SiegeBattleResult r) => string.Join(" | ", r.TurnLogs.Where(l => l.IsAlly && l.SkillName == "쿨")
        .Select(l => $"T{l.Turn} {l.ActorName} {(l.Description ?? "").Split(" 시전")[0]}"));
    string TopX(SiegeBattleResult r) => string.Join(" / ", r.CharacterResults.OrderByDescending(x => x.TotalDamage).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}"));
    string HpX(SiegeBattleResult r) => string.Join(" / ", r.CharacterResults.Select(c => $"{c.CharacterName} {(c.Died ? "사망" : $"{c.MinHpPct:F0}%")}{(c.LethalSaves > 0 ? $"(넘김 {c.LethalSaves})" : "")}"));
    var swX = System.Diagnostics.Stopwatch.StartNew();
    var r0X = SiegeOptimizer.EvaluateBuild(cX, ptX, sbX.Formation, plX);
    Console.WriteLine($"═══ 로테강화 {day} [{teamKey}] {profile} · {sbX.Formation} · 스킬턴 {plX.Count}칸 · 흔들기 {kicks}회{(drawX != null ? $" · 추첨 시드 {drawX}" : "")}");
    Console.WriteLine($"  출발: {r0X.TotalScore:N0} (사망 {r0X.Deaths?.Count ?? 0}) · {TopX(r0X)}");
    Console.WriteLine($"    시전: {CastsX(r0X)}");
    var (bestP, bestSc) = Descend(plX);
    Console.WriteLine($"  내려가기: {bestSc.T:N0} ({bestSc.T - r0X.TotalScore:+#,0;-#,0}) · 평가 {evalsX:N0}회 · {swX.Elapsed.TotalMinutes:F1}분");
    for (int k = 0; k < kicks; k++)
    {
        var q = new List<RotationDecision>(bestP);
        int moves = 2 + rngX.Next(2);
        for (int m = 0; m < moves; m++)
        {
            int i = rngX.Next(q.Count);
            switch (rngX.Next(3))
            {
                case 0: q[i] = choicesX[rngX.Next(choicesX.Count)]; break;
                case 1: { int j = rngX.Next(q.Count); (q[i], q[j]) = (q[j], q[i]); break; }
                default: { var d = q[i]; q.RemoveAt(i); q.Insert(rngX.Next(q.Count + 1), d); break; }
            }
        }
        var (p2, s2) = Descend(q);
        if (BetterX(s2, bestSc))
        {
            Console.WriteLine($"  흔들기 {k + 1}: {bestSc.T:N0} → {s2.T:N0} · 평가 {evalsX:N0}회 · {swX.Elapsed.TotalMinutes:F1}분");
            bestP = p2; bestSc = s2;
        }
    }
    var r1X = SiegeOptimizer.EvaluateBuild(cX, ptX, sbX.Formation, bestP);
    Console.WriteLine($"  결과: {r1X.TotalScore:N0} ({r1X.TotalScore - r0X.TotalScore:+#,0;-#,0}, 사망 {r1X.Deaths?.Count ?? 0}) · {TopX(r1X)} · 평가 {evalsX:N0}회 · {swX.Elapsed.TotalMinutes:F1}분");
    Console.WriteLine($"    최저 HP: {HpX(r1X)}");
    Console.WriteLine($"    시전: {CastsX(r1X)}");
    foreach (var dth in r1X.Deaths ?? new()) Console.WriteLine($"    사망: T{dth.Turn} {dth.AllyName} ({dth.Cause})");
    bool betterX = SiegeOptimizer.IsBetterBuild(r1X.TotalScore, r1X.RankScore, r0X.TotalScore, r0X.RankScore);
    if (betterX && drawX == null)
    {
        var nbX = SiegeBuildStore.Capture(ptX, sbX.Formation, ptX.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList(), bestP);
        nbX.Day = day; nbX.Profile = profile + "_로테강화"; nbX.Route = RouteName(route);
        nbX.Score = Math.Round(r1X.TotalScore); nbX.RankScore = Math.Round(r1X.RankScore); nbX.Deaths = r1X.Deaths?.Count ?? 0;
        nbX.InGameBuffTargeting = ingame; nbX.EngineHash = engineHash; nbX.GitCommit = gitHead; nbX.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        nbX.StartOrder = sbX.StartOrder; nbX.SearchMinutes = Math.Round(swX.Elapsed.TotalMinutes, 1);
        nbX.Pet = sbX.Pet ?? new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = PETPOT };
        nbX.TargetScore = sbX.TargetScore; nbX.Log = (sbX.Log ?? new()).ToList();
        string xpath = System.IO.Path.Combine(outDir, $"build_{day}_{profile}_로테강화{(route == SiegeSearchRoute.Standard ? "_정석" : "")}_{teamKey}.json");
        SiegeBuildStore.Save(xpath, nbX);
        Console.WriteLine($"  [저장] {xpath}");
    }
    else Console.WriteLine(drawX != null ? "  추첨 판 진단 — 저장 안 함" : "  더 오르지 않음 — 저장 안 함");
    return;
}

// ── 한타=영웅:스킬(평타|1|2):라운드:대상 [켬=비스킷1,리나2]: 저장된 빌드에서 그 영웅이 그 라운드의 그 적을 한 번 때릴 때의 피해 분해.
//   인게임에서 본 숫자(치명·약점 여부별)와 맞대어 어느 계수가 다른지 찾는 용도. 상시 패시브·펫은 항상 포함, 액티브 버프/디버프는 `켬=`으로 지정.
string hitArg = Val("한타=");
if (hitArg != null)
{
    var hp = hitArg.Split(':');
    var sbH = SiegeBuildStore.Load(PathFor(route));
    if (sbH == null || hp.Length < 4) { Console.WriteLine("사용: 한타=영웅:평타|1|2:라운드:대상 [켬=비스킷1,리나2] (저장된 빌드 필요)"); return; }
    var ptH = SiegeBuildStore.ToParty(sbH);
    int IxH(string n) => ptH.FindIndex(b => b.Character.Name == n);
    int diH = IxH(hp[0]);
    var stH = hp[1] == "평타" ? SkillType.Normal : hp[1] == "1" ? SkillType.Skill1 : SkillType.Skill2;
    var skH = ptH[diH].Character.Skills.First(k => k.SkillType == stH);
    int roundH = int.Parse(hp[2]);
    var actH = (Val("켬=") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
        .Select(t => (IxH(t[..^1]), t[^1] == '1' ? SkillType.Skill1 : SkillType.Skill2)).ToList();
    var hbH = SiegeOptimizer.EvaluateHit(MakeCfg(ptH, null), ptH, sbH.Formation, diH, skH, roundH, hp[3], 100, actH);
    var ipH = hbH.Input; var dH = hbH.Detail;
    Console.WriteLine($"═══ 한타 {day} R{roundH} {hp[3]} ← {hp[0]} {skH.Name} · 켠 액티브: {(actH.Count == 0 ? "없음" : Val("켬="))}");
    foreach (var lg in hbH.Logs) Console.WriteLine("    · " + lg);
    Console.WriteLine($"  [{hp[0]} 버프] {hbH.DealerBuffs}");
    Console.WriteLine($"  [{hp[3]} 디버프] {hbH.TargetDebuffs}");
    Console.WriteLine($"  공격력 {ipH.FinalAtk:N0} · 치확 {ipH.CritChance}% · 치피 {ipH.CritDamage}% · 약확 {ipH.WeakChance}% · 약피 {ipH.WeakpointDmg}% · 피증 {ipH.DmgDealt}% · 타입피증 {ipH.DmgDealtType}% · 피해증폭 ×{1 + ipH.DmgAmp / 100:0.00} · 보스피증 {ipH.DmgDealtBoss}%(보스 대상 {ipH.IsTargetBoss}) · 1-3인기 {ipH.Dmg1to3}% · 3인기 {ipH.Dmg3}% · 4-5인기 {ipH.Dmg4to5}% · 방무 {ipH.ArmorPen}%");
    Console.WriteLine($"  대상 방어 {hbH.TargetDef} · 방깎 {ipH.DefReduction}% · 받피증 {ipH.DmgTakenIncrease}% · 취약 {ipH.Vulnerability}% · 보스취약 {ipH.BossVulnerability}% · 대상수 감쇄 {ipH.TargetCountReduction}% · 물/마 감쇄 ×{hbH.ReductionMult:F2}");
    Console.WriteLine($"  배율 {dH.SkillRatio * 100:0}% · 방어계수 {dH.DefCoefficient:F3} · 피증계수 {dH.DamageMultiplier:F3}");
    Console.WriteLine($"  치명+약점 {hbH.Combos[(true, true)]:N0} | 치명만 {hbH.Combos[(true, false)]:N0} | 약점만 {hbH.Combos[(false, true)]:N0} | 둘 다 아님 {hbH.Combos[(false, false)]:N0} (기댓값 {hbH.Expected:N0})");
    return;
}

// ── 차이분해=<기준 프로필|정식>: 이 프로필의 저장 빌드(A — 예: 영상에서 옮긴 유저 빌드)와 기준 빌드(B — 예: 탐색 빌드)를 같은 편성에서 비교한다.
//   항목(영웅별 장비 4부위·장신구·전용장비, 진형·자리, 스킬 순서)을 하나씩 상대 빌드 것으로 바꿔 넣고 추첨 평균(적 난수·치명·약점을 판마다 추첨)이
//   얼마나 달라지는지 잰다. 양쪽 방향을 다 잰다(A에 B 항목 / B에 A 항목) — 항목끼리 맞물려 있으면 두 값이 다르게 나온다.
//   「A 쪽이 낫다」 = A가 좋은 이유(B가 탐색 빌드면 탐색이 놓친 것), 「B 쪽이 낫다」 = A의 개선점. 저장하지 않는다. `분해표본=N`(기본 100).
string diffArg = Val("차이분해=");
if (diffArg != null)
{
    string profBaseD = profTag != null ? profile.Replace("_" + profTag, "") : profile;
    string profB = diffArg == "정식" ? profBaseD : profBaseD + "_" + diffArg;
    string pathB = System.IO.Path.Combine(outDir, $"build_{day}_{profB}{(route == SiegeSearchRoute.Standard ? "_정석" : "")}_{teamKey}.json");
    var bdA = SiegeBuildStore.Load(PathFor(route)); var bdB = SiegeBuildStore.Load(pathB);
    if (bdA == null || bdB == null) { Console.WriteLine($"저장된 빌드 없음 (A {(bdA == null ? "없음" : "있음")} {PathFor(route)} / B {(bdB == null ? "없음" : "있음")} {pathB})"); return; }
    int nD = int.TryParse(Val("분해표본="), out var nd0) && nd0 > 0 ? nd0 : 100;
    string J(object o) => System.Text.Json.JsonSerializer.Serialize(o);
    SiegeSavedBuild CloneD(SiegeSavedBuild x) => System.Text.Json.JsonSerializer.Deserialize<SiegeSavedBuild>(J(x));
    (double Mean, int DeathRuns, double Min, string Who) MeasureD(SiegeSavedBuild x)
    {
        var pt = SiegeBuildStore.ToParty(x); var pl = SiegeBuildStore.ToPlan(x, pt); var c = MakeCfg(pt, null);
        double sum = 0, min = double.MaxValue; int dr = 0; var who = new Dictionary<string, int>();
        for (int i = 1; i <= nD; i++)
        {
            var r = SiegeOptimizer.EvaluateBuildSeed(c, pt, x.Formation, pl, i - 1, i);
            sum += r.RankScore; min = Math.Min(min, r.RankScore);
            if ((r.Deaths?.Count ?? 0) > 0) { dr++; foreach (var d in r.Deaths.Select(d => d.AllyName).Distinct()) who[d] = who.GetValueOrDefault(d) + 1; }
        }
        return (sum / nD, dr, min, string.Join(" ", who.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
    }
    string GearDesc(SiegeSavedBuild.HeroDto h)
    {
        var sets = h.Gear.GroupBy(g => g.Set).OrderByDescending(g => g.Count()).Select(g => $"{g.Key}{g.Count()}");
        var mains = h.Gear.Select(g => g.Main.Replace("치명타확률%", "치확").Replace("치명타피해%", "치피").Replace("약점공격확률%", "약확").Replace("공격력%", "공%"));
        var subs = h.Gear.SelectMany(g => g.Subs).GroupBy(x => x.Stat).OrderByDescending(g => g.Sum(x => x.Tier))
            .Select(g => $"{g.Key.Replace("치명타확률%", "치확").Replace("치명타피해%", "치피").Replace("약점공격확률%", "약확").Replace("공격력%", "공%")} {g.Sum(x => x.Tier)}");
        return $"{string.Join("+", sets)} · 메인 {string.Join("/", mains)} · 부옵 티어합 {string.Join(", ", subs)}";
    }
    string AccDesc(SiegeSavedBuild.HeroDto h) => h.Accessory == null ? "없음" : $"{h.Accessory.Grade}성 {(string.IsNullOrEmpty(h.Accessory.Ring) ? h.Accessory.Main + " / " + h.Accessory.Sub : h.Accessory.Ring + " (" + h.Accessory.Main + " / " + h.Accessory.Sub + ")")}";
    string ExDesc(SiegeSavedBuild.HeroDto h) => h.Exclusive == null ? "없음" : string.Join(", ", h.Exclusive.Tuning.GroupBy(t => t.Option + "(" + t.Grade + ")").Select(g => $"{g.Key}×{g.Count()}"));
    string PosDesc(SiegeSavedBuild x) => $"{x.Formation} · " + string.Join(" ", x.Heroes.OrderBy(h => h.Slot).Select(h => $"{h.Slot}.{h.Name}{(h.Back ? "(후)" : "")}"));

    Console.WriteLine($"═══ 차이분해 {day} [{teamKey}] · A = {profile} / B = {profB} · 추첨 {nD}판");
    var swD = System.Diagnostics.Stopwatch.StartNew();
    var mA = MeasureD(bdA); var mB = MeasureD(bdB);
    Console.WriteLine($"  A: 추첨 평균 {mA.Mean:N0} · 최저 {mA.Min:N0} · 사망 있는 판 {mA.DeathRuns}/{nD}{(mA.Who.Length > 0 ? " (" + mA.Who + ")" : "")}");
    Console.WriteLine($"  B: 추첨 평균 {mB.Mean:N0} · 최저 {mB.Min:N0} · 사망 있는 판 {mB.DeathRuns}/{nD}{(mB.Who.Length > 0 ? " (" + mB.Who + ")" : "")}");
    Console.WriteLine($"  B − A = {mB.Mean - mA.Mean:+#,0;-#,0}");

    // 항목 목록: (이름, A 설명, B 설명, src의 항목을 dst에 넣는 함수)
    var items = new List<(string Name, string DescA, string DescB, Action<SiegeSavedBuild, SiegeSavedBuild> Put)>();
    foreach (var hA in bdA.Heroes.OrderBy(h => h.Slot))
    {
        var hB = bdB.Heroes.FirstOrDefault(h => h.Name == hA.Name);
        if (hB == null) continue;
        string nm = hA.Name;
        SiegeSavedBuild.HeroDto H(SiegeSavedBuild x) => x.Heroes.First(h => h.Name == nm);
        if (J(hA.Gear) != J(hB.Gear))
            items.Add(($"{nm} 장비", GearDesc(hA), GearDesc(hB), (dst, src) => H(dst).Gear = CloneD(src).Heroes.First(h => h.Name == nm).Gear));
        if (J(hA.Accessory) != J(hB.Accessory))
            items.Add(($"{nm} 장신구", AccDesc(hA), AccDesc(hB), (dst, src) => H(dst).Accessory = CloneD(src).Heroes.First(h => h.Name == nm).Accessory));
        if (J(hA.Exclusive?.Tuning) != J(hB.Exclusive?.Tuning))
            items.Add(($"{nm} 전용장비", ExDesc(hA), ExDesc(hB), (dst, src) => H(dst).Exclusive = CloneD(src).Heroes.First(h => h.Name == nm).Exclusive));
        if (hA.Transcend != hB.Transcend || hA.Awakened != hB.Awakened || J(hA.Potential) != J(hB.Potential) || J(hA.Enhanced) != J(hB.Enhanced))
            Console.WriteLine($"  ※ {nm}: 초월·각성·잠재·강화가 서로 다름(A {hA.Transcend}초월 잠재 {hA.Potential?.Atk}/{hA.Potential?.Def}/{hA.Potential?.Hp} · B {hB.Transcend}초월 잠재 {hB.Potential?.Atk}/{hB.Potential?.Def}/{hB.Potential?.Hp}) — 분해에 넣지 않음");
    }
    if (bdA.Formation != bdB.Formation || J(bdA.Heroes.OrderBy(h => h.Name).Select(h => (h.Name, h.Slot, h.Back).ToString())) != J(bdB.Heroes.OrderBy(h => h.Name).Select(h => (h.Name, h.Slot, h.Back).ToString())))
        items.Add(("진형·자리", PosDesc(bdA), PosDesc(bdB), (dst, src) =>
        {
            dst.Formation = src.Formation; dst.BackRow = src.BackRow.ToList();
            foreach (var h in dst.Heroes) { var o = src.Heroes.First(x => x.Name == h.Name); h.Slot = o.Slot; h.Back = o.Back; }
        }));
    if (J(bdA.Rotation) != J(bdB.Rotation))
        items.Add(("스킬 순서", $"{bdA.Rotation.Count}칸", $"{bdB.Rotation.Count}칸", (dst, src) => dst.Rotation = CloneD(src).Rotation));

    Console.WriteLine("──── 서로 다른 항목 ────");
    foreach (var it in items) { Console.WriteLine($"  [{it.Name}]"); Console.WriteLine($"      A: {it.DescA}"); Console.WriteLine($"      B: {it.DescB}"); }

    var rows = new List<(string Name, double dAB, int drAB, double dBA, int drBA)>();
    foreach (var it in items)
    {
        var xa = CloneD(bdA); it.Put(xa, bdB); var ra = MeasureD(xa);   // A에 B 항목
        var xb = CloneD(bdB); it.Put(xb, bdA); var rb = MeasureD(xb);   // B에 A 항목
        rows.Add((it.Name, ra.Mean - mA.Mean, ra.DeathRuns, rb.Mean - mB.Mean, rb.DeathRuns));
    }
    Console.WriteLine("──── 항목별 영향 (추첨 평균 변화 · 사망 있는 판) ────");
    Console.WriteLine($"  기준: A 사망 있는 판 {mA.DeathRuns}/{nD} · B {mB.DeathRuns}/{nD}");
    Console.WriteLine("  항목 | A에 B 것을 넣으면 | B에 A 것을 넣으면 | 판정");
    foreach (var r in rows.OrderByDescending(r => r.dAB - r.dBA))
    {
        string verdict = r.dAB > 0 && r.dBA < 0 ? "B 쪽이 낫다" : r.dAB < 0 && r.dBA > 0 ? "A 쪽이 낫다" : r.dAB > 0 && r.dBA > 0 ? "섞는 쪽이 낫다(맞물림)" : r.dAB < 0 && r.dBA < 0 ? "제 빌드 안에서만 맞다(맞물림)" : "차이 없음";
        Console.WriteLine($"  {r.Name} | {r.dAB:+#,0;-#,0} (사망 {r.drAB}/{nD}) | {r.dBA:+#,0;-#,0} (사망 {r.drBA}/{nD}) | {verdict}");
    }
    Console.WriteLine($"  ({swD.Elapsed.TotalMinutes:F1}분)");
    return;
}

// ── 부옵다듬기: 저장된 빌드에 부옵 다듬기 단계만 돌린다 (SiegeOptimizer.RunSubPolish). 결과는 `_다듬기` 프로필에 따로 저장 ──
if (args.Contains("부옵다듬기"))
{
    var sbP = SiegeBuildStore.Load(PathFor(route));
    if (sbP == null) { Console.WriteLine($"저장된 빌드 없음 ({PathFor(route)})"); return; }
    var ptP = SiegeBuildStore.ToParty(sbP); var plP = SiegeBuildStore.ToPlan(sbP, ptP);
    var cP = MakeCfg(ptP, null);
    var beforeP = SiegeOptimizer.EvaluateBuild(cP, ptP, sbP.Formation, plP);
    double jBeforeP = SiegeOptimizer.SampleMean(cP, ptP, sbP.Formation, plP, JUDGE_FINAL);
    Console.WriteLine($"═══ 부옵다듬기 {day} [{teamKey}] {profile} · {RouteName(route)}");
    Console.WriteLine($"  출발: 탐색 점수 {beforeP.TotalScore:N0} (사망 {beforeP.Deaths?.Count ?? 0}) · 추첨 평균({JUDGE_FINAL}판) {jBeforeP:N0}");
    var swP = System.Diagnostics.Stopwatch.StartNew();
    var (rP, logP, chP) = new SiegeOptimizer().RunSubPolish(cP, ptP, sbP.Formation, plP);
    foreach (var l in logP) Console.WriteLine("    " + l);
    if (!chP) { Console.WriteLine($"  결과: 바뀌지 않음 — 저장 안 함 ({swP.Elapsed.TotalMinutes:F1}분)"); return; }
    var afterP = SiegeOptimizer.EvaluateBuild(cP, ptP, sbP.Formation, plP);
    double jAfterP = SiegeOptimizer.SampleMean(cP, ptP, sbP.Formation, plP, JUDGE_FINAL);
    Console.WriteLine($"  결과: 탐색 점수 {afterP.TotalScore:N0} (사망 {afterP.Deaths?.Count ?? 0}) · 추첨 평균({JUDGE_FINAL}판) {jAfterP:N0} ({jAfterP - jBeforeP:+#,0;-#,0}) · {swP.Elapsed.TotalMinutes:F1}분");
    var nbP = SiegeBuildStore.Capture(ptP, sbP.Formation, ptP.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList(), plP);
    nbP.Day = day; nbP.Profile = profile + "_다듬기"; nbP.Route = RouteName(route);
    nbP.Score = Math.Round(afterP.TotalScore); nbP.RankScore = Math.Round(afterP.RankScore); nbP.Deaths = afterP.Deaths?.Count ?? 0;
    nbP.SampleMean = Math.Round(jAfterP); nbP.SampleCount = JUDGE_FINAL;
    nbP.InGameBuffTargeting = ingame; nbP.EngineHash = engineHash; nbP.GitCommit = gitHead; nbP.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    nbP.StartOrder = sbP.StartOrder; nbP.SearchMinutes = Math.Round(swP.Elapsed.TotalMinutes, 1);
    nbP.Pet = sbP.Pet ?? new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = PETPOT };
    nbP.TargetScore = sbP.TargetScore; nbP.Log = (sbP.Log ?? new()).Concat(logP).ToList();
    string ppath = System.IO.Path.Combine(outDir, $"build_{day}_{profile}_다듬기{(route == SiegeSearchRoute.Standard ? "_정석" : "")}_{teamKey}.json");
    SiegeBuildStore.Save(ppath, nbP);
    Console.WriteLine($"  [저장] {ppath}");
    return;
}

// ── 수령자급: 저장된 빌드에 공격력 순위 단계(수령 자급 포함)만 다시 돌린다 (SiegeOptimizer.RunAtkRank) ──
//   「공격력이 가장 높은 아군」 버프 수령자를 바꿔 보되, 수령 여부가 바뀌는 영웅의 부옵(치확·약확·치피·공격력%)을 다시 맞춘 뒤에 비교한다.
//   결과는 `_자급` 프로필에 따로 저장한다(저장된 빌드는 그대로). 표본 판정(일요일 기본, `표본판정=N`/`표본판정끔`)을 그대로 따른다.
if (args.Contains("수령자급"))
{
    var sbQ = SiegeBuildStore.Load(PathFor(route));
    if (sbQ == null) { Console.WriteLine($"저장된 빌드 없음 ({PathFor(route)})"); return; }
    var ptQ = SiegeBuildStore.ToParty(sbQ); var plQ = SiegeBuildStore.ToPlan(sbQ, ptQ);
    var cQ = MakeCfg(ptQ, null);
    string TopQ(SiegeBattleResult r) => string.Join(" / ", r.CharacterResults.OrderByDescending(x => x.TotalDamage).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}"));
    var beforeQ = SiegeOptimizer.EvaluateBuild(cQ, ptQ, sbQ.Formation, plQ);
    double jBefore = SiegeOptimizer.SampleMean(cQ, ptQ, sbQ.Formation, plQ, JUDGE_FINAL);
    Console.WriteLine($"═══ 수령자급 {day} [{teamKey}] {profile} · {RouteName(route)} · 판정 {(judgeN > 0 ? $"추첨 평균({judgeN}판)" : "기댓값")}");
    Console.WriteLine($"  출발: 기댓값 {beforeQ.TotalScore:N0} (사망 {beforeQ.Deaths?.Count ?? 0}) · 추첨 평균({JUDGE_FINAL}판) {jBefore:N0} · {TopQ(beforeQ)}");
    var swQ = System.Diagnostics.Stopwatch.StartNew();
    var (rQ, pQ, logQ, chQ) = new SiegeOptimizer().RunAtkRank(cQ, ptQ, sbQ.Formation, plQ);
    foreach (var l in logQ) Console.WriteLine("    " + l);
    if (!chQ) { Console.WriteLine($"  결과: 바뀌지 않음 — 저장 안 함 ({swQ.Elapsed.TotalMinutes:F1}분)"); return; }
    var afterQ = SiegeOptimizer.EvaluateBuild(cQ, ptQ, sbQ.Formation, pQ);
    double jAfter = SiegeOptimizer.SampleMean(cQ, ptQ, sbQ.Formation, pQ, JUDGE_FINAL);
    Console.WriteLine($"  결과: 기댓값 {afterQ.TotalScore:N0} (사망 {afterQ.Deaths?.Count ?? 0}) · 추첨 평균({JUDGE_FINAL}판) {jAfter:N0} ({jAfter - jBefore:+#,0;-#,0}) · {TopQ(afterQ)} · {swQ.Elapsed.TotalMinutes:F1}분");
    Console.WriteLine("    순서: " + string.Join(" ", pQ.Select(d => SiegeCounterfactual.CastName(d, ptQ))));
    var nbQ = SiegeBuildStore.Capture(ptQ, sbQ.Formation, ptQ.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList(), pQ);
    nbQ.Day = day; nbQ.Profile = profile + "_자급"; nbQ.Route = RouteName(route);
    nbQ.Score = Math.Round(afterQ.TotalScore); nbQ.RankScore = Math.Round(afterQ.RankScore); nbQ.Deaths = afterQ.Deaths?.Count ?? 0;
    nbQ.SampleMean = Math.Round(jAfter); nbQ.SampleCount = JUDGE_FINAL;
    nbQ.InGameBuffTargeting = ingame; nbQ.EngineHash = engineHash; nbQ.GitCommit = gitHead; nbQ.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    nbQ.StartOrder = sbQ.StartOrder; nbQ.SearchMinutes = Math.Round(swQ.Elapsed.TotalMinutes, 1);
    nbQ.Pet = sbQ.Pet ?? new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = PETPOT };
    nbQ.TargetScore = sbQ.TargetScore; nbQ.Log = (sbQ.Log ?? new()).Concat(logQ).ToList();
    string qpath = System.IO.Path.Combine(outDir, $"build_{day}_{profile}_자급{(route == SiegeSearchRoute.Standard ? "_정석" : "")}_{teamKey}.json");
    SiegeBuildStore.Save(qpath, nbQ);
    Console.WriteLine($"  [저장] {qpath}");
    return;
}

// ── 이어가기: 저장된 빌드의 장비를 그대로 출발점으로 두고(장비 처음부터 탐색 안 함) 로테 다듬기 이후 단계만 다시 돈다 (진단) ──
//   교차(여러 저장 빌드의 영웅별 장비를 바꿔 끼운 것)로 만든 빌드를 이어서 다듬을 때 쓴다. 저장된 순서는 씨앗.
//   결과는 `_<이어태그>` 프로필에 따로 저장한다(기본 "이어"). 진형=/후열= 로 구조를 바꿔 줄 수 있다.
if (args.Contains("이어가기"))
{
    var sbK = SiegeBuildStore.Load(PathFor(route));
    if (sbK == null) { Console.WriteLine($"저장된 빌드 없음 ({PathFor(route)})"); return; }
    var pt0 = SiegeBuildStore.ToParty(sbK); var pl0 = SiegeBuildStore.ToPlan(sbK, pt0);
    var beforeK = SiegeOptimizer.EvaluateBuild(MakeCfg(pt0, null), pt0, sbK.Formation, pl0);
    string formK = formationArg ?? sbK.Formation;
    var backK = backArg ?? pt0.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList();
    string tagK = Val("이어태그=") ?? "이어";
    string TopK(SiegeBattleResult r) => string.Join(" / ", r.CharacterResults.OrderByDescending(x => x.TotalDamage).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}"));
    string HpK(SiegeBattleResult r) => string.Join(" / ", r.CharacterResults.Select(c => $"{c.CharacterName} {(c.Died ? "사망" : $"{c.MinHpPct:F0}%")}{(c.LethalSaves > 0 ? $"(넘김 {c.LethalSaves})" : "")}"));
    Console.WriteLine($"═══ 이어가기 {day} [{teamKey}] {profile} · {formK} 후열 {string.Join(",", backK)}");
    Console.WriteLine($"  출발: {beforeK.TotalScore:N0} (사망 {beforeK.Deaths?.Count ?? 0}) · {TopK(beforeK)}");
    Console.WriteLine($"    최저 HP: {HpK(beforeK)}");
    var ptK = SiegeBuildStore.ToParty(sbK); var plK = SiegeBuildStore.ToPlan(sbK, ptK);
    var cK = MakeCfg(ptK, new List<List<RotationDecision>> { plK });
    cK.AutoEquip = false; cK.SearchExclusiveWeapon = false; cK.CoordinateAscentGear = false;
    cK.ForcedFormation = formK; cK.ForcedBackRow = backK;
    cK.OnStage = (nm, r) => Console.WriteLine($"    · {nm}: {r.BestScore:N0} (사망 {r.BestResult?.Deaths?.Count ?? 0})");
    var swK = System.Diagnostics.Stopwatch.StartNew();
    var oK = new SiegeOptimizer().Optimize(cK);
    Console.WriteLine($"  결과: {oK.BestScore:N0} (사망 {oK.BestResult?.Deaths?.Count ?? 0}) · {TopK(oK.BestResult)} · {swK.Elapsed.TotalMinutes:F1}분");
    Console.WriteLine($"    최저 HP: {HpK(oK.BestResult)}");
    if (oK.BestRotationPlan != null) Console.WriteLine("    순서: " + string.Join(" ", oK.BestRotationPlan.Select(d => SiegeCounterfactual.CastName(d, oK.BestParty))));
    bool betterK = oK.BestRankScore > beforeK.RankScore;
    var nbK = betterK ? SiegeBuildStore.Capture(oK.BestParty, oK.BestFormation, oK.BestBackRow, oK.BestRotationPlan) : sbK;
    if (betterK)
    {
        nbK.Day = day; nbK.Route = RouteName(route);
        nbK.Score = Math.Round(oK.BestScore); nbK.RankScore = Math.Round(oK.BestRankScore); nbK.Deaths = oK.BestResult?.Deaths?.Count ?? 0;
        nbK.InGameBuffTargeting = ingame; nbK.EngineHash = engineHash; nbK.GitCommit = gitHead; nbK.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        nbK.StartOrder = sbK.StartOrder; nbK.SearchMinutes = Math.Round(swK.Elapsed.TotalMinutes, 1);
        nbK.Pet = sbK.Pet ?? new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = PETPOT };
        nbK.TargetScore = sbK.TargetScore; nbK.Log = oK.GearLog.ToList();
    }
    nbK.Profile = profile + "_" + tagK;
    string kpath = System.IO.Path.Combine(outDir, $"build_{day}_{profile}_{tagK}{(route == SiegeSearchRoute.Standard ? "_정석" : "")}_{teamKey}.json");
    SiegeBuildStore.Save(kpath, nbK);
    Console.WriteLine($"  [저장] {(betterK ? "다듬은 빌드" : "출발 빌드 그대로(더 오르지 않음)")} → {kpath}");
    return;
}

// ── 보강: 저장된 빌드의 스킬 순서를 그대로 두고 생존 반지·생존 장비만 다시 맞춘다 (RefitSurvival) ──
//   불사탐색으로 찾은 순서(딜 천장)를 `프로필=`로 복사해 온 뒤 "이 순서를 실제로 버티려면 얼마가 드는가"를 잴 때 쓴다.
//   더 높아지면 그 프로필에 저장한다.
if (args.Contains("보강"))
{
    string rpath = PathFor(route);
    var sbR = SiegeBuildStore.Load(rpath);
    if (sbR == null) { Console.WriteLine("저장된 빌드 없음"); return; }
    var rparty = SiegeBuildStore.ToParty(sbR); var rplan = SiegeBuildStore.ToPlan(sbR, rparty);
    var rcfg = MakeCfg(rparty, null);
    string DStr(SiegeBattleResult r) => r.Deaths == null || r.Deaths.Count == 0 ? "사망 0" : $"사망 {r.Deaths.Count} (" + string.Join(", ", r.Deaths.Select(d => $"T{d.Turn} {d.AllyName}←{d.Cause} · 남은 스킬턴 {d.AllySkillTurnsLeft}")) + ")";
    string Top(SiegeBattleResult r) => string.Join(" / ", r.CharacterResults.OrderByDescending(x => x.TotalDamage).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}"));
    Console.WriteLine($"═══ 보강(순서 고정·생존만 다시) {day} [{teamKey}] {profile} · {RouteName(route)}");
    var rb = SiegeOptimizer.EvaluateBuild(rcfg, rparty, sbR.Formation, rplan);
    Console.WriteLine($"  보강 전: {rb.TotalScore:N0} (랭크 {rb.RankScore:N0}) · {DStr(rb)}");
    var rlog = new List<string>(); var swR2 = System.Diagnostics.Stopwatch.StartNew();
    var ra = new SiegeOptimizer().RefitSurvival(rcfg, rparty, sbR.Formation, rplan, rlog);
    foreach (var l in rlog.Where(l => l.StartsWith("["))) Console.WriteLine("    " + l);
    Console.WriteLine($"  보강 후: {ra.TotalScore:N0} (랭크 {ra.RankScore:N0}) · {DStr(ra)} · {swR2.Elapsed.TotalMinutes:F1}분");
    Console.WriteLine($"    기여: {Top(ra)}");
    foreach (var l in ra.TurnLogs.Where(l => l.IsAlly && l.SkillName == "쿨")) Console.Write($" T{l.Turn} {l.ActorName} {(l.Description ?? "").Split(" 시전")[0]} |");
    Console.WriteLine();
    foreach (var h in rparty)
        Console.WriteLine($"    [{h.Character.Name}] {string.Join("+", h.Equipment.GetActiveSets().Select(x => $"{x.SetName}{x.PieceCount}"))} · 장신구 {h.Equipment?.Accessory?.RingName ?? h.Equipment?.Accessory?.MainOption}/{h.Equipment?.Accessory?.SubOption}");
    if (SiegeOptimizer.IsBetterBuild(ra.TotalScore, ra.RankScore, rb.TotalScore, rb.RankScore))
    {
        var rback = rparty.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList();
        var nbR = SiegeBuildStore.Capture(rparty, sbR.Formation, rback, rplan);
        nbR.Day = day; nbR.Profile = profile; nbR.Route = RouteName(route);
        nbR.Score = Math.Round(ra.TotalScore); nbR.RankScore = Math.Round(ra.RankScore); nbR.Deaths = ra.Deaths?.Count ?? 0;
        nbR.InGameBuffTargeting = ingame; nbR.EngineHash = engineHash; nbR.GitCommit = gitHead; nbR.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        nbR.StartOrder = sbR.StartOrder; nbR.SearchMinutes = Math.Round(sbR.SearchMinutes + swR2.Elapsed.TotalMinutes, 1);
        nbR.Pet = sbR.Pet ?? new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = 72 };
        nbR.History = sbR.History; nbR.TargetScore = sbR.TargetScore; nbR.Stages = (sbR.Stages ?? new()).ToList();
        SiegeBuildStore.Save(rpath, nbR);
        Console.WriteLine($"  [저장] {rb.TotalScore:N0} → {ra.TotalScore:N0} → {rpath}");
    }
    return;
}

// ── 탱커: 다시 탐색하지 않고, 저장된 빌드에 "탱커형 지원 전환" 단계만 돌린다 (SiegeOptimizer.RunTankSupport) ──
//   딜 기여가 거의 없는 지원 영웅을 탱커 장비로 바꿔 생존 여유를 산다(점수를 조금 내줄 수 있음 — SearchTankSupport 설명).
//   결과는 `_탱커` 프로필 파일에 따로 저장한다(저장된 빌드는 그대로). 확인: `프로필=<태그>_탱커 불러오기 턴로그`.
if (args.Contains("탱커"))
{
    var sbK = SiegeBuildStore.Load(PathFor(route));
    if (sbK == null) { Console.WriteLine($"저장된 빌드 없음 ({PathFor(route)})"); return; }
    var ptK = SiegeBuildStore.ToParty(sbK); var plK = SiegeBuildStore.ToPlan(sbK, ptK);
    var cfgK = MakeCfg(ptK, null);
    string MK(SiegeBattleResult r) => string.Join(" / ", r.CharacterResults.Select(c => $"{c.CharacterName} {(c.Died ? "사망" : $"{c.MinHpPct:F0}%")}{(c.LethalSaves > 0 ? $"(넘김 {c.LethalSaves})" : "")}"));
    var beforeK = SiegeOptimizer.EvaluateBuild(cfgK, ptK, sbK.Formation, plK);
    Console.WriteLine($"═══ 탱커 전환 {day} [{teamKey}] {profile} · {RouteName(route)}");
    Console.WriteLine($"  시작 {beforeK.TotalScore:N0} (랭크 {beforeK.RankScore:N0}, 사망 {beforeK.Deaths?.Count ?? 0}) · 최저 HP: {MK(beforeK)}");
    var swK = System.Diagnostics.Stopwatch.StartNew();
    var (rK, pK, logK, adoptedK) = new SiegeOptimizer().RunTankSupport(cfgK, ptK, sbK.Formation, plK);
    foreach (var l in logK) Console.WriteLine("  " + l);
    if (!adoptedK) { Console.WriteLine($"  채택 없음 — 저장하지 않습니다. ({swK.Elapsed.TotalMinutes:F1}분)"); return; }
    var chkK = SiegeOptimizer.EvaluateBuild(cfgK, ptK, sbK.Formation, pK);
    Console.WriteLine($"  결과 {chkK.TotalScore:N0} (랭크 {chkK.RankScore:N0}, 사망 {chkK.Deaths?.Count ?? 0}) · 최저 HP: {MK(chkK)} · {swK.Elapsed.TotalMinutes:F1}분");
    Console.WriteLine("    기여: " + string.Join(" / ", chkK.CharacterResults.OrderByDescending(x => x.TotalDamage).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}")));
    var backK = ptK.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList();
    var nbK = SiegeBuildStore.Capture(ptK, sbK.Formation, backK, pK);
    nbK.Day = day; nbK.Profile = profile + "_탱커"; nbK.Route = RouteName(route);
    nbK.Score = Math.Round(chkK.TotalScore); nbK.RankScore = Math.Round(chkK.RankScore); nbK.Deaths = chkK.Deaths?.Count ?? 0;
    nbK.InGameBuffTargeting = ingame; nbK.EngineHash = engineHash; nbK.GitCommit = gitHead; nbK.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    nbK.StartOrder = sbK.StartOrder; nbK.SearchMinutes = Math.Round(sbK.SearchMinutes + swK.Elapsed.TotalMinutes, 1);
    nbK.Pet = sbK.Pet ?? new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = PETPOT };
    nbK.TargetScore = sbK.TargetScore;
    nbK.Stages = (sbK.Stages ?? new()).ToList();
    nbK.Stages.Add(new SiegeSavedBuild.StageDto { Name = "탱커 전환(단계)", Score = nbK.Score, RankScore = nbK.RankScore, Deaths = nbK.Deaths, Order = string.Join(",", ptK.Select(x => x.Character.Name)) });
    nbK.Log = (sbK.Log ?? new()).Concat(logK).ToList();
    foreach (var l in DiffLines(sbK, nbK)) Console.WriteLine("    바뀐 것: " + l);
    string kpath = System.IO.Path.Combine(outDir, $"build_{day}_{profile}_탱커{(route == SiegeSearchRoute.Standard ? "_정석" : "")}_{teamKey}.json");
    SiegeBuildStore.Save(kpath, nbK);
    Console.WriteLine($"  [저장] {kpath}");
    return;
}

// ── 생존조합: 불사탐색으로 찾은 빌드(프로필 `_불사`)에서 출발해 실제 조건의 빌드로 내려온다 (RelaxImmortality) ──
//   먼저 `불사탐색`으로 딜 천장 빌드를 저장해 둬야 한다. 결과는 `_생존조합` 프로필에 저장하고,
//   저장된 고점 빌드보다 높으면 고점 빌드도 갱신한다(최고 빌드만 유지).
if (args.Contains("생존조합"))
{
    string immPath = System.IO.Path.Combine(outDir, $"build_{day}_{profile}_불사_{teamKey}.json");
    var sbI = SiegeBuildStore.Load(immPath);
    if (sbI == null) { Console.WriteLine($"불사 빌드 없음 — 먼저 `불사탐색`을 붙여 탐색하세요. ({immPath})"); return; }
    var ptI = SiegeBuildStore.ToParty(sbI); var plI = SiegeBuildStore.ToPlan(sbI, ptI);
    var cfgI = MakeCfg(ptI, null);
    string DSI(SiegeBattleResult r) => r.Deaths == null || r.Deaths.Count == 0 ? "사망 0" : $"사망 {r.Deaths.Count} (" + string.Join(", ", r.Deaths.Select(d => $"T{d.Turn} {d.AllyName}←{d.Cause} · 남은 스킬턴 {d.AllySkillTurnsLeft}")) + ")";
    Console.WriteLine($"═══ 생존 조합 {day} [{teamKey}] {profile} — 불사 빌드 {sbI.Score:N0}에서 출발");
    var swI = System.Diagnostics.Stopwatch.StartNew();
    var (rI, pI, logI) = new SiegeOptimizer().RelaxImmortality(cfgI, ptI, sbI.Formation, plI);
    foreach (var l in logI) Console.WriteLine("  " + l);
    Console.WriteLine($"  결과: {rI.TotalScore:N0} (랭크 {rI.RankScore:N0}) · {DSI(rI)} · {swI.Elapsed.TotalMinutes:F1}분");
    Console.WriteLine("    기여: " + string.Join(" / ", rI.CharacterResults.OrderByDescending(x => x.TotalDamage).Select(x => $"{x.CharacterName} {x.TotalDamage:N0}")));
    Console.WriteLine("    시전: " + string.Join(" | ", rI.TurnLogs.Where(l => l.IsAlly && l.SkillName == "쿨").Select(l => $"T{l.Turn} {l.ActorName} {(l.Description ?? "").Split(" 시전")[0]}")));
    var backI = ptI.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList();
    var nbI = SiegeBuildStore.Capture(ptI, sbI.Formation, backI, pI);
    nbI.Day = day; nbI.Profile = profile; nbI.Route = "고점";
    nbI.Score = Math.Round(rI.TotalScore); nbI.RankScore = Math.Round(rI.RankScore); nbI.Deaths = rI.Deaths?.Count ?? 0;
    nbI.InGameBuffTargeting = ingame; nbI.EngineHash = engineHash; nbI.GitCommit = gitHead; nbI.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    nbI.StartOrder = sbI.StartOrder; nbI.SearchMinutes = Math.Round(sbI.SearchMinutes + swI.Elapsed.TotalMinutes, 1);
    nbI.Pet = sbI.Pet ?? new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = 72 };
    nbI.TargetScore = sbI.TargetScore;
    nbI.Log = logI.ToList();
    foreach (var l in DiffLines(sbI, nbI)) Console.WriteLine("    불사 빌드에서 바뀐 것: " + l);
    string relPath = System.IO.Path.Combine(outDir, $"build_{day}_{profile}_생존조합_{teamKey}.json");
    SiegeBuildStore.Save(relPath, nbI);
    Console.WriteLine($"  [저장] {relPath}");
    string peakPathI = PathFor(SiegeSearchRoute.Peak);
    var savedI = SiegeBuildStore.Load(peakPathI);
    double sTotI = double.NegativeInfinity, sRankI = double.NegativeInfinity;
    if (savedI != null) { var ev = Evaluate(savedI); sTotI = ev.Res.TotalScore; sRankI = ev.Res.RankScore; }
    if (SiegeOptimizer.IsBetterBuild(rI.TotalScore, rI.RankScore, sTotI, sRankI))
    {
        if (savedI != null)
        {
            nbI.History = savedI.History; nbI.TargetScore = savedI.TargetScore;
            nbI.Stages = (savedI.Stages ?? new()).ToList();
            nbI.Log = (savedI.Log ?? new()).Concat(logI).ToList();
        }
        nbI.Stages.Add(new SiegeSavedBuild.StageDto { Name = "생존 조합(불사 순서에서 출발)", Score = nbI.Score, RankScore = nbI.RankScore, Deaths = nbI.Deaths, Order = string.Join(",", ptI.Select(x => x.Character.Name)) });
        SiegeBuildStore.Save(peakPathI, nbI);
        Console.WriteLine($"  [저장·고점] {(savedI == null ? "새 빌드" : $"갱신 {sTotI:N0} →")} {rI.TotalScore:N0} → {peakPathI}");
    }
    else Console.WriteLine($"  [유지·고점] 저장된 빌드 {sTotI:N0}(랭크 {sRankI:N0})가 생존 조합 결과 {rI.TotalScore:N0}(랭크 {rI.RankScore:N0}) 이상 — 바꾸지 않습니다.");
    return;
}

// ── 장신구비교=라이언: 저장된 빌드에서 그 영웅의 6성 장신구 옵션 2개 조합을 전부 바꿔 끼워 본다 (저장 안 함) ──
//   조합마다 그 영웅의 부옵 티어(치확·약확 ↔ 치피·공격력%)를 ① 평균 최대로 다시 맞춘 점수와 ② 거기서 N판 기대 최대로 맞춘 점수를 낸다
//   — 장신구가 치확을 주면 부옵의 치확을 치피로 돌릴 수 있으므로, 부옵을 다시 맞춰야 공정한 비교가 된다.
string accCmp = Val("장신구비교=");
if (accCmp != null)
{
    var sbA = SiegeBuildStore.Load(PathFor(route));
    if (sbA == null) { Console.WriteLine("저장된 빌드 없음"); return; }
    int triesA = int.TryParse(Val("판="), out var ta) ? ta : 5;
    int sampA = int.TryParse(Val("표본="), out var sa) ? sa : 300;
    var ptA = SiegeBuildStore.ToParty(sbA); var plA = SiegeBuildStore.ToPlan(sbA, ptA);
    var cfgA = MakeCfg(ptA, null);
    var hA = ptA.FirstOrDefault(x => x.Character.Name == accCmp);
    if (hA?.Equipment?.Accessory == null) { Console.WriteLine($"영웅 없음: {accCmp}"); return; }
    var origAcc = hA.Equipment.Accessory;
    var slotsA = hA.Equipment.GetEquipments().SelectMany(e => e.SubSlots).ToList();
    var tiers0 = slotsA.Select(x => x.Tier).ToList();
    // `옵션=보피증%,1-3인기%,치명타확률%` — 비교할 옵션을 줄인다(기본 5종 = 10조합)
    string[] opts = Val("옵션=")?.Split(',', StringSplitOptions.RemoveEmptyEntries) ?? new[] { "보피증%", "1-3인기%", "피증%", "치명타확률%", "약점공격확률%" };
    string[] chanceA = { "치명타확률%", "약점공격확률%" }; string[] powerA = { "치명타피해%", "공격력%" };
    var pairsA = chanceA.SelectMany(c => powerA.SelectMany(w => new[] { (From: c, To: w), (From: w, To: c) })).ToList();
    string StatA()
    {
        var bs = new BattleSimulator();
        var bc = new BattleConfig { AllyParty = ptA, AllyPet = pet, PetStar = 6, PetEnhance = 3, PetOptionAtkRate = PETPOT, FormationName = sbA.Formation };
        var stt = bs.InitializeCharacterState(bc, hA, ptA.IndexOf(hA)); var dd = stt.DisplayStats;
        return $"치확 {dd.Cri:0.#}·치피 {dd.Cri_Dmg:0.#}·약확 {dd.Wek:0.#}";
    }
    Console.WriteLine($"═══ 장신구 비교 {day} [{teamKey}] {profile} · {RouteName(route)} — {accCmp} (현재 {origAcc.RingName ?? origAcc.MainOption}/{origAcc.SubOption}) · 부옵 재조정 포함, 저장 안 함");
    var rows = new List<(string Name, double Ev, string EvStat, double Mean, double B5, string B5Stat)>();
    for (int i = 0; i < opts.Length; i++)
        for (int j = i + 1; j < opts.Length; j++)
        {
            for (int k = 0; k < slotsA.Count; k++) slotsA[k].Tier = tiers0[k];
            hA.Equipment.Accessory = new Accessory { Grade = 6, MainOption = opts[i], SubOption = opts[j] };
            // ① 평균(기댓값) 최대로 부옵 재조정
            double cur = SiegeOptimizer.EvaluateBuild(cfgA, ptA, sbA.Formation, plA).RankScore;
            for (bool moved = true; moved;)
            {
                moved = false; GameDamageCalculator.Models.SubStatSlot ba = null, bb = null; double bv = cur;
                foreach (var e in hA.Equipment.GetEquipments())
                    foreach (var (f, t) in pairsA)
                    {
                        var a = e.SubSlots.FirstOrDefault(x => x.StatName == f && x.Tier > 1);
                        var b = e.SubSlots.FirstOrDefault(x => x.StatName == t && x.Tier < 6);
                        if (a == null || b == null) continue;
                        a.Tier--; b.Tier++;
                        double v = SiegeOptimizer.EvaluateBuild(cfgA, ptA, sbA.Formation, plA).RankScore;
                        a.Tier++; b.Tier--;
                        if (v > bv + 1) { bv = v; ba = a; bb = b; }
                    }
                if (ba != null) { ba.Tier--; bb.Tier++; cur = bv; moved = true; }
            }
            string evStat = StatA();
            // ② 거기서 N판 기대 최대로
            var (_, aft) = new SiegeOptimizer().TuneBestOfN(cfgA, ptA, sbA.Formation, plA, null, triesA, sampA, 16, 0.0, new[] { accCmp });
            rows.Add(($"{opts[i]} + {opts[j]}", cur, evStat, aft.Mean, aft.BestOfN, StatA()));
            Console.WriteLine($"  {opts[i]} + {opts[j]}: 평균 최대 {cur:N0} ({evStat}) · {triesA}판 기대 최대 {aft.BestOfN:N0} (그때 평균 {aft.Mean:N0}, {StatA()})");
        }
    for (int k = 0; k < slotsA.Count; k++) slotsA[k].Tier = tiers0[k];
    hA.Equipment.Accessory = origAcc;
    Console.WriteLine("  ── 평균 순 ──");
    foreach (var r in rows.OrderByDescending(r => r.Ev)) Console.WriteLine($"    {r.Ev,12:N0}  {r.Name}");
    Console.WriteLine($"  ── {triesA}판 기대 순 ──");
    foreach (var r in rows.OrderByDescending(r => r.B5)) Console.WriteLine($"    {r.B5,12:N0}  {r.Name}");
    return;
}

// ── 다섯판: 저장된 빌드(평균 최대)를 "하루 N판 중 최고점 기대"가 최대가 되게 부옵 티어를 손본다 (TuneBestOfN) ──
//   `다섯판 [판=5] [표본=300]`. 결과는 프로필 꼬리표 `_N판`으로 따로 저장 — 원래 빌드는 그대로. 확인: `프로필=5판 불러오기`.
if (args.Contains("다섯판"))
{
    var sbT = SiegeBuildStore.Load(PathFor(route));
    if (sbT == null) { Console.WriteLine("저장된 빌드 없음"); return; }
    int triesT = int.TryParse(Val("판="), out var tt) ? tt : 5;
    int sampT = int.TryParse(Val("표본="), out var st) ? st : 300;
    var ptT = SiegeBuildStore.ToParty(sbT); var plT = SiegeBuildStore.ToPlan(sbT, ptT);
    var cfgT = MakeCfg(ptT, null);
    Console.WriteLine($"═══ {triesT}판 기대 손질 {day} [{teamKey}] {profile} · {RouteName(route)}");
    var ev0 = SiegeOptimizer.EvaluateBuild(cfgT, ptT, sbT.Formation, plT);
    var big0 = SiegeOptimizer.ScoreDistribution(cfgT, ptT, sbT.Formation, plT, 2000, triesT);
    string DistStr(SiegeOptimizer.ScoreDist d) => $"평균 {d.Mean:N0} · 하위10% {d.P10:N0} · 중앙 {d.P50:N0} · 상위10% {d.P90:N0} · 최고 {d.Max:N0} · ★{d.Tries}판 중 최고 기대 {d.BestOfN:N0}";
    // 목표 점수(`고점=` 또는 저장된 유저 최고점)를 한 판에 넘길 확률 — 순위표 최고점은 여러 날·여러 판 중 한 번 터진 값이라
    //   "N판 기대"와 별개로 "그 점수가 이 빌드로 나오기는 하는가"를 본다. 2000판 추첨(시드 1..2000).
    double? tgtT = targetArg ?? sbT.TargetScore;
    string PAbove()
    {
        if (tgtT == null) return "";
        int hitT = 0; const int KT = 2000;
        for (int i = 1; i <= KT; i++) { cfgT.CritSampleSeed = i; if (SiegeOptimizer.EvaluateBuild(cfgT, ptT, sbT.Formation, plT).TotalScore >= tgtT.Value) hitT++; }
        cfgT.CritSampleSeed = null;
        return $"\n    목표 {tgtT.Value:N0} 이상: {hitT}/{KT}판 ({100.0 * hitT / KT:0.##}%)";
    }
    string StatsOf(BattleCharacter h)
    {
        var bs = new BattleSimulator();
        var bc = new BattleConfig { AllyParty = ptT, AllyPet = pet, PetStar = 6, PetEnhance = 3, PetOptionAtkRate = PETPOT, FormationName = sbT.Formation };
        var stt = bs.InitializeCharacterState(bc, h, ptT.IndexOf(h)); var dd = stt.DisplayStats;
        return $"공 {stt.FinalAtk:N0} · 치확 {dd.Cri:0.#} · 치피 {dd.Cri_Dmg:0.#} · 약확 {dd.Wek:0.#}";
    }
    Console.WriteLine($"  손질 전: 기댓값 {ev0.TotalScore:N0} (사망 {ev0.Deaths?.Count ?? 0})");
    Console.WriteLine($"    2000판: {DistStr(big0)}{PAbove()}");
    foreach (var h in ptT) Console.WriteLine($"    [{h.Character.Name}] {StatsOf(h)}");
    var tlog = new List<string>();
    // 약확은 기본으로 건드리지 않는다(약점은 항상 터져야 한다는 지침). `약확허용`을 붙이면 약확도 옮겨 본다.
    new SiegeOptimizer().TuneBestOfN(cfgT, ptT, sbT.Formation, plT, tlog, triesT, sampT, lockWeak: !args.Contains("약확허용"), supportKillPass: !args.Contains("처치확정끔"));
    foreach (var l in tlog) Console.WriteLine("    " + l);
    var ev1 = SiegeOptimizer.EvaluateBuild(cfgT, ptT, sbT.Formation, plT);
    var big1 = SiegeOptimizer.ScoreDistribution(cfgT, ptT, sbT.Formation, plT, 2000, triesT);
    Console.WriteLine($"  손질 후: 기댓값 {ev1.TotalScore:N0} ({ev1.TotalScore - ev0.TotalScore:+#,0;-#,0}, 사망 {ev1.Deaths?.Count ?? 0})");
    Console.WriteLine($"    2000판: {DistStr(big1)}{PAbove()}");
    Console.WriteLine($"    {triesT}판 중 최고 기대 {big0.BestOfN:N0} → {big1.BestOfN:N0} ({big1.BestOfN - big0.BestOfN:+#,0;-#,0})");
    foreach (var h in ptT) Console.WriteLine($"    [{h.Character.Name}] {StatsOf(h)}");
    var backT = ptT.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList();
    var nbT = SiegeBuildStore.Capture(ptT, sbT.Formation, backT, plT);
    nbT.Day = day; nbT.Profile = profile + $"_{triesT}판"; nbT.Route = RouteName(route);
    nbT.Score = Math.Round(ev1.TotalScore); nbT.RankScore = Math.Round(ev1.RankScore); nbT.Deaths = ev1.Deaths?.Count ?? 0;
    nbT.InGameBuffTargeting = ingame; nbT.EngineHash = engineHash; nbT.GitCommit = gitHead; nbT.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    nbT.StartOrder = sbT.StartOrder; nbT.SearchMinutes = sbT.SearchMinutes;
    nbT.Pet = sbT.Pet ?? new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = 72 };
    nbT.TargetScore = sbT.TargetScore;
    nbT.Log = tlog.Concat(new[] { $"[{triesT}판 기대] 손질 전 2000판: {DistStr(big0)}", $"[{triesT}판 기대] 손질 후 2000판: {DistStr(big1)}" }).ToList();
    foreach (var l in DiffLines(sbT, nbT)) Console.WriteLine("    바뀐 것: " + l);
    string tpath = System.IO.Path.Combine(outDir, $"build_{day}_{profile}_{triesT}판{(route == SiegeSearchRoute.Standard ? "_정석" : "")}_{teamKey}.json");
    SiegeBuildStore.Save(tpath, nbT);
    Console.WriteLine($"  [저장] {tpath}");
    return;
}

//   더 높아지면 그 빌드로 저장한 뒤 아래 리포트로 이어진다(탐색은 건너뜀).
bool stageOnly = args.Contains("단계");
if (stageOnly)
{
    Console.WriteLine($"═══ 단계(순서 편집+생존 보강) {day} [{teamKey}] {profile}");
    foreach (var rt in route == SiegeSearchRoute.Standard ? new[] { SiegeSearchRoute.Standard } : new[] { SiegeSearchRoute.Standard, SiegeSearchRoute.Peak })
    {
        string spath = PathFor(rt);
        var sb0 = SiegeBuildStore.Load(spath);
        if (sb0 == null) { Console.WriteLine($"[{RouteName(rt)}] 저장된 빌드 없음"); continue; }
        var sparty = SiegeBuildStore.ToParty(sb0);
        var splan = SiegeBuildStore.ToPlan(sb0, sparty);
        var scfg = MakeCfg(sparty, null);
        var swS = System.Diagnostics.Stopwatch.StartNew();
        var before = SiegeOptimizer.EvaluateBuild(scfg, sparty, sb0.Formation, splan);
        Console.WriteLine($"[{RouteName(rt)}] 시작 {before.TotalScore:N0} (랭크 {before.RankScore:N0}, 사망 {before.Deaths?.Count ?? 0})");
        var (sr, sp, slog) = new SiegeOptimizer().RunEditSurvival(scfg, sparty, sb0.Formation, splan);
        foreach (var l in slog) Console.WriteLine("    " + l);
        if (!SiegeOptimizer.IsBetterBuild(sr.TotalScore, sr.RankScore, before.TotalScore, before.RankScore))
        {
            Console.WriteLine($"[{RouteName(rt)}] 더 나은 빌드 없음 — 저장된 빌드를 그대로 둡니다. ({swS.Elapsed.TotalMinutes:F1}분)");
            continue;
        }
        var chk = SiegeOptimizer.EvaluateBuild(scfg, sparty, sb0.Formation, sp);
        var sback = sparty.Where(x => x.IsBackPosition).Select(x => x.Character.Name).ToList();
        var nb2 = SiegeBuildStore.Capture(sparty, sb0.Formation, sback, sp);
        nb2.Day = day; nb2.Profile = profile; nb2.Route = RouteName(rt);
        nb2.Score = Math.Round(chk.TotalScore); nb2.RankScore = Math.Round(chk.RankScore); nb2.Deaths = chk.Deaths?.Count ?? 0;
        nb2.InGameBuffTargeting = ingame; nb2.EngineHash = engineHash; nb2.GitCommit = gitHead; nb2.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        nb2.StartOrder = sb0.StartOrder; nb2.SearchMinutes = Math.Round(sb0.SearchMinutes + swS.Elapsed.TotalMinutes, 1);
        nb2.Pet = sb0.Pet ?? new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = 72 };
        nb2.History = sb0.History; nb2.TargetScore = sb0.TargetScore;
        nb2.Stages = (sb0.Stages ?? new()).ToList();
        nb2.Stages.Add(new SiegeSavedBuild.StageDto
        {
            Name = "순서 편집+생존 보강(단계)", Score = nb2.Score, RankScore = nb2.RankScore, Deaths = nb2.Deaths,
            Order = string.Join(",", sparty.Select(x => x.Character.Name)), Standard = rt == SiegeSearchRoute.Standard,
        });
        nb2.Log = (sb0.Log ?? new()).Concat(slog).ToList();
        SiegeBuildStore.Save(spath, nb2);
        Console.WriteLine($"[저장·{RouteName(rt)}] {before.TotalScore:N0} → {chk.TotalScore:N0} ({chk.TotalScore - before.TotalScore:+#,0;-#,0}, 사망 {nb2.Deaths}) · {swS.Elapsed.TotalMinutes:F1}분 → {spath}");
    }
    Console.WriteLine();
}

// 같은 엔진에서 이미 기록한 빌드(지문)는 다시 적지 않는다
var seenTrials = SiegeTrialStore.Load(trialPath).Where(t => t.EngineHash == engineHash && !t.Adopted).Select(t => t.Fingerprint).ToHashSet();

// 저장된 빌드를 지금 엔진·지금 조건으로 다시 점수 낸다. (전용장비를 DB 영웅에 다시 꽂으므로 탐색 전후 각각 호출)
(SiegeBattleResult Res, List<BattleCharacter> Party, List<RotationDecision> Plan) Evaluate(SiegeSavedBuild b)
{
    var party = SiegeBuildStore.ToParty(b);
    var plan = SiegeBuildStore.ToPlan(b, party);
    var res = SiegeOptimizer.EvaluateBuild(MakeCfg(party, null), party, b.Formation, plan);
    return (res, party, plan);
}
// 표본 판정 점수 — 저장된 빌드를 추첨 시드 1..JUDGE_FINAL로 한 판씩 돌린 평균. (Evaluate처럼 전용장비를 DB 영웅에 다시 꽂는다)
double JudgeBuild(SiegeSavedBuild b)
{
    var party = SiegeBuildStore.ToParty(b);
    var plan = SiegeBuildStore.ToPlan(b, party);
    return SiegeOptimizer.SampleMean(MakeCfg(party, null), party, b.Formation, plan, JUDGE_FINAL);
}

// ── 1) 저장된 빌드 확인 (경로별 저장 파일) ──
Slot LoadSlot(SiegeSearchRoute r)
{
    var s = new Slot { Route = r, Name = RouteName(r), Path = PathFor(r) };
    s.Saved = SiegeBuildStore.Load(s.Path);
    if (s.Saved == null) { Console.WriteLine($"[저장된 빌드·{s.Name}] 없음"); return s; }
    var ev = Evaluate(s.Saved);
    s.SavedTotal = ev.Res.TotalScore; s.SavedRank = ev.Res.RankScore;
    int deaths = ev.Res.Deaths?.Count ?? 0;
    string fresh = s.Saved.EngineHash == engineHash ? "같은 엔진" : "엔진 변경됨";
    Console.WriteLine($"[저장된 빌드·{s.Name}] 저장 당시 {s.Saved.Score:N0} → 현재 재생 {s.SavedTotal:N0} (랭크 {s.SavedRank:N0}, 사망 {deaths}) · {fresh} · {s.Saved.SavedAt} · 출발 {s.Saved.StartOrder}");
    if (s.Saved.InGameBuffTargeting != ingame) Console.WriteLine($"  ⚠ 저장 당시 타게팅({(s.Saved.InGameBuffTargeting ? "인게임" : "DW")})과 지금 설정이 다릅니다.");
    s.History = s.Saved.History ?? new();
    if (s.History.Count == 0 && s.Saved.StartOrder != null)   // 기록 필드가 생기기 전에 저장된 파일
        s.History.Add(new SiegeSavedBuild.RunDto
        {
            StartOrder = s.Saved.StartOrder, FinalOrder = string.Join(",", s.Saved.Heroes.OrderBy(h => h.Slot).Select(h => h.Name)),
            Score = s.Saved.Score, RankScore = s.Saved.RankScore, Deaths = s.Saved.Deaths, Minutes = s.Saved.SearchMinutes,
            At = s.Saved.SavedAt, EngineHash = s.Saved.EngineHash,
        });
    // 빌드는 그대로 두고 점수만 현재 엔진 값으로 (파일에는 탐색 모드에서 저장할 때 반영)
    s.Saved.Score = Math.Round(s.SavedTotal); s.Saved.RankScore = Math.Round(s.SavedRank); s.Saved.Deaths = deaths; s.Saved.EngineHash = engineHash;
    s.Saved.Route ??= s.Name;
    s.Best = s.Saved; s.BestTotal = s.SavedTotal; s.BestRank = s.SavedRank;
    return s;
}

Console.WriteLine($"═══ {day} [{string.Join(",", teamNames)}] {profile} — {RouteName(route)} 경로");
var std = LoadSlot(SiegeSearchRoute.Standard);
var peak = route == SiegeSearchRoute.Peak ? LoadSlot(SiegeSearchRoute.Peak) : null;
var primary = peak ?? std;
double? target = route == SiegeSearchRoute.Peak ? targetArg ?? peak.Saved?.TargetScore : null;
if (target != null) Console.WriteLine($"[유저 최고점] {target:N0}");

if (loadOnly && primary.Saved == null)
{
    Console.WriteLine("불러올 빌드가 없습니다. '불러오기' 없이 실행해 먼저 탐색하세요.");
    return;
}

string Gap(double score, double basis) => $"{(score - basis) / basis * 100:+0.0;-0.0}%";
// 정규 근사로 "기댓값보다 zσ 이상 잘 나오는 판"이 몇 판 중 1판인지 (Abramowitz–Stegun erfc 근사)
string OneIn(double z)
{
    double x = Math.Abs(z) / Math.Sqrt(2), t = 1 / (1 + 0.3275911 * x);
    double erfc = t * (0.254829592 + t * (-0.284496736 + t * (1.421413741 + t * (-1.453152027 + t * 1.061405429)))) * Math.Exp(-x * x);
    double pUp = z >= 0 ? erfc / 2 : 1 - erfc / 2;
    return pUp <= 0 ? "∞" : Math.Max(1, Math.Round(1 / pUp)).ToString("N0");
}

// ── 2) 탐색 (불러오기면 생략) ──
void Offer(Slot slot, SiegeSavedBuild b, double total, double rank, SiegeSavedBuild.RunDto run)
{
    slot.History.Add(run);
    if (slot.History.Count > 40) slot.History.RemoveRange(0, slot.History.Count - 40);
    // 표본 판정이면 추첨 평균이 높은 쪽을 남긴다(기댓값은 낮아도 됨). 아니면 기존대로 랭크 점수 → 실제 점수.
    bool better; string jnote = "";
    if (judgeN > 0)
    {
        double jNew = JudgeBuild(b);
        b.SampleMean = Math.Round(jNew); b.SampleCount = JUDGE_FINAL;
        if (slot.Best == null) better = true;
        else
        {
            if (double.IsNaN(slot.BestJudge))
            {
                slot.BestJudge = JudgeBuild(slot.Best);
                slot.Best.SampleMean = Math.Round(slot.BestJudge); slot.Best.SampleCount = JUDGE_FINAL;
            }
            better = jNew > slot.BestJudge;
            jnote = $" · 추첨 평균({JUDGE_FINAL}판) {slot.BestJudge:N0} → {jNew:N0}";
        }
        if (better) slot.BestJudge = jNew;
    }
    else better = SiegeOptimizer.IsBetterBuild(total, rank, slot.BestTotal, slot.BestRank);
    if (better)
    {
        Console.WriteLine((slot.Best == null ? $"  [저장·{slot.Name}] 새 빌드 {total:N0}" : $"  [저장·{slot.Name}] 갱신 {slot.BestTotal:N0} → {total:N0}") + jnote);
        slot.Best = b; slot.BestTotal = total; slot.BestRank = rank; slot.BestIsNew = true;
    }
    else
    {
        Console.WriteLine(judgeN > 0
            ? $"  [유지·{slot.Name}] 저장된 빌드 {slot.BestTotal:N0}의 추첨 평균이 이번 결과 {total:N0} 이상{jnote} — 빌드를 바꾸지 않습니다."
            : $"  [유지·{slot.Name}] 저장된 빌드 {slot.BestTotal:N0}가 이번 결과 {total:N0} 이상 — 빌드를 바꾸지 않습니다.");
        // 같은 점수로 다시 찾았는데 저장 빌드에 단계별 점수가 없으면(예전 파일) 이번 탐색의 것을 채운다
        if (Math.Abs(total - slot.BestTotal) < 1 && (slot.Best.Stages == null || slot.Best.Stages.Count == 0)) slot.Best.Stages = b.Stages;
    }
    slot.Best.History = slot.History;
    if (slot.Route == SiegeSearchRoute.Peak && target != null) slot.Best.TargetScore = target;
    SiegeBuildStore.Save(slot.Path, slot.Best);   // 출발 순서 하나가 끝날 때마다 저장 — 중간에 끊겨도 그때까지의 최고가 남는다
}

if (!loadOnly && !stageOnly && judgeN == 0 && profTag == null && !quick && !immortalSearch)
{
    Console.WriteLine("표본판정끔 으로 탐색할 때는 프로필=이름 과 함께 써야 합니다(추첨 평균 기준 저장 빌드 보호).");
    return;
}
if (!loadOnly && !stageOnly)
{
    // 출발 순서 후보: 입력 순서 → 뒤집은 순서 → 한 칸씩 돌린 순서. 같은 엔진에서 이미 돌린 순서는 건너뛴다.
    var cands = new List<List<string>> { teamNames.ToList(), Enumerable.Reverse(teamNames).ToList() };
    for (int r = 1; r < teamNames.Count; r++) cands.Add(teamNames.Skip(r).Concat(teamNames.Take(r)).ToList());
    cands = cands.GroupBy(o => string.Join(",", o)).Select(g => g.First()).ToList();
    // 진형=(후열=)을 강제한 탐색은 같은 출발 순서라도 다른 탐색이다 — 출발 표시에 진형을 붙여 따로 센다.
    string formTag = formationArg != null ? $" ·{formationArg}{(backArg != null ? " 후열 " + string.Join("+", backArg) : "")}" : "";
    var tried = primary.History.Where(h => h.EngineHash == engineHash).GroupBy(h => h.StartOrder).ToDictionary(g => g.Key, g => g.Max(h => h.Score));
    var todo = new List<List<string>>();
    foreach (var o in cands)
    {
        if (todo.Count >= starts) break;
        string key = string.Join(",", o) + formTag;
        if (!force && tried.TryGetValue(key, out var prev)) { Console.WriteLine($"[건너뜀] 출발 {key} — 이 엔진에서 이미 탐색함({prev:N0}). 다시 돌리려면 '다시'."); continue; }
        todo.Add(o);
    }
    if (todo.Count == 0) Console.WriteLine("탐색할 새 출발 순서가 없습니다 — 저장된 빌드를 그대로 보여 줍니다. (팀= 순서를 바꾸거나 '다시')");

    var found = new List<SiegeSavedBuild>();
    for (int si = 0; si < todo.Count; si++)
    {
        var order = todo[si];
        string startOrder = string.Join(",", order) + formTag;
        var team = order.Select(Hero).ToList();
        var seedBuilds = new[] { peak?.Best, std.Best }.Where(b => b != null).Concat(found).Distinct().ToList();
        var seeds = seedBuilds.Select(b => SiegeBuildStore.ToPlan(b, team)).Where(p => p.Count > 0).ToList();
        var cfg = MakeCfg(team, seeds);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var stages = new List<SiegeSavedBuild.StageDto>();

        SiegeSavedBuild Snap(SiegeOptimizerResult r, string routeName)
        {
            var b = SiegeBuildStore.Capture(r.BestParty, r.BestFormation, r.BestBackRow, r.BestRotationPlan);
            b.Day = day; b.Profile = profile; b.Route = routeName;
            b.Score = Math.Round(r.BestScore); b.RankScore = Math.Round(r.BestRankScore);
            b.Deaths = r.BestResult?.Deaths?.Count ?? 0; b.InGameBuffTargeting = ingame;
            b.EngineHash = engineHash; b.GitCommit = gitHead; b.SavedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            b.StartOrder = startOrder; b.SearchMinutes = Math.Round(sw.Elapsed.TotalMinutes, 1);
            b.Pet = new SiegeSavedBuild.PetDto { Name = petName, Star = 6, Enhance = 3, PotentialAtkRate = 72 };
            b.Log = r.GearLog.ToList();
            b.Stages = stages.Select(s => new SiegeSavedBuild.StageDto { Name = s.Name, Score = s.Score, RankScore = s.RankScore, Deaths = s.Deaths, Order = s.Order, Standard = s.Standard }).ToList();
            return b;
        }
        SiegeSavedBuild.RunDto Run(SiegeSavedBuild b) => new()
        {
            StartOrder = startOrder, FinalOrder = string.Join(",", b.Heroes.OrderBy(h => h.Slot).Select(h => h.Name)),
            Score = b.Score, RankScore = b.RankScore, Deaths = b.Deaths, Minutes = b.SearchMinutes, At = b.SavedAt, EngineHash = engineHash,
        };

        // 시도 기록 — 평가된 후보(OnTrial)와 단계별 채택 빌드(OnStage)를 그 자리에서 복사해 trials_*.jsonl 에 덧붙인다.
        //   party는 탐색이 계속 고쳐 쓰는 공유 객체라 콜백 안에서 바로 옮겨 적는다. 스킬 순서는 같은 빌드를 한 번 더 돌려 얻는다.
        int trialSeq = 0, trialNew = 0;
        void RecordTrial(string phase, bool adopted, List<BattleCharacter> party, string formation, List<RotationDecision> plan, SiegeBattleResult r)
        {
            if (r == null || party == null || party.Count == 0) return;
            try
            {
                var back = party.Where(p => p.IsBackPosition).Select(p => p.Character.Name).ToList();
                // 버프 수령자 강제(공격력 순위 탐색의 가정 평가) 중이면 그 순서도 지문·기록에 넣는다 — 빌드만으로는 재현되지 않는 점수
                var forced = cfg.HighestAtkAllyOrder?.Where(i => i >= 0 && i < party.Count).Select(i => party[i].Character.Name).ToList();
                string fp = SiegeTrialStore.Fingerprint(SiegeBuildStore.Capture(party, formation, back, plan))
                    + (forced != null ? "|강제:" + string.Join(">", forced) + (cfg.HighestAtkAllyOverrideCdrOnly ? "(쿨감만)" : "") : "");
                if (!adopted && !seenTrials.Add(fp)) return;   // 같은 빌드를 다시 평가한 것 — 이미 기록됨
                var replay = plan != null && plan.Count > 0 ? SiegeOptimizer.ReplayWithCasts(cfg, party, formation, plan) : null;
                var rec = SiegeTrialStore.Make(party, formation, plan, r, replay, penalty);
                rec.At = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"); rec.Day = day; rec.Profile = profile; rec.TeamKey = teamKey;
                rec.StartOrder = startOrder; rec.Phase = phase; rec.Seq = trialSeq++; rec.Adopted = adopted;
                rec.EngineHash = engineHash; rec.GitCommit = gitHead;
                rec.ForcedBuffOrder = forced; rec.ForcedCdrOnly = forced != null && cfg.HighestAtkAllyOverrideCdrOnly;
                rec.Fingerprint = fp;
                SiegeTrialStore.Append(trialPath, rec);
                trialNew++;
            }
            catch (Exception ex) { Console.WriteLine($"    [시도 기록 실패] {phase}: {ex.Message}"); }
        }
        cfg.OnTrial = t => RecordTrial(t.Phase, false, t.Team, t.Formation, t.Plan, t.Result);

        // 정석 경로가 끝난 시점의 결과를 그 자리에서 복사해 둔다(이후 고점 단계가 같은 객체를 고쳐 쓴다).
        SiegeSavedBuild stdSnap = null; double stdTotal = 0, stdRank = 0;
        cfg.OnStage = (name, r) =>
        {
            if (name != SiegeOptimizerConfig.StandardStage)
            {
                // 채택 빌드의 자리(후열)를 파티에 맞춰 놓고 기록한 뒤 되돌린다 — 직전 후보 평가의 자리 표시가 남아 있을 수 있다.
                var flags = r.BestParty.Select(p => p.IsBackPosition).ToList();
                var backSet = new HashSet<string>(r.BestBackRow ?? new List<string>());
                foreach (var p in r.BestParty) p.IsBackPosition = backSet.Contains(p.Character.Name);
                RecordTrial(name, true, r.BestParty, r.BestFormation, r.BestRotationPlan, r.BestResult);
                for (int i = 0; i < flags.Count; i++) r.BestParty[i].IsBackPosition = flags[i];
            }
            if (name == SiegeOptimizerConfig.StandardStage)
            {
                foreach (var s in stages) s.Standard = true;
                stdSnap = Snap(r, "정석"); stdTotal = r.BestScore; stdRank = r.BestRankScore;
                return;
            }
            var st = new SiegeSavedBuild.StageDto
            {
                Name = name, Score = Math.Round(r.BestScore), RankScore = Math.Round(r.BestRankScore),
                Deaths = r.BestResult?.Deaths?.Count ?? 0, Order = string.Join(",", r.BestParty.Select(x => x.Character.Name)),
            };
            stages.Add(st);
            Console.WriteLine($"    · {name}: {st.Score:N0} (사망 {st.Deaths}){(target != null ? $" · 유저 대비 {Gap(st.Score, target.Value)}" : "")} · {sw.Elapsed.TotalMinutes:F1}분");
        };

        Console.WriteLine($"[탐색 {si + 1}/{todo.Count}] 출발 {startOrder}");
        var o2 = new SiegeOptimizer().Optimize(cfg);
        sw.Stop();
        string finalOrder = string.Join(",", o2.BestParty.Select(x => x.Character.Name));
        Console.WriteLine($"  → {o2.BestScore:N0} (랭크 {o2.BestRankScore:N0}, 사망 {o2.BestResult?.Deaths?.Count ?? 0}) · {o2.BestFormation} 후열 {string.Join(",", o2.BestBackRow)} · 최종 순서 {finalOrder} · {sw.Elapsed.TotalMinutes:F1}분"
            + (target != null ? $" · 유저 최고점 대비 {Gap(o2.BestScore, target.Value)}" : ""));
        // 공격력 순위 단계의 중복 생략·검증 요약 — 빌드가 채택되지 않으면 로그가 버려지므로 여기서 찍는다
        foreach (var l in o2.GearLog.Where(x => x.Contains("같은 수령자") || x.Contains("[공격력 순위·검증]")))
            Console.WriteLine("  " + l);
        Console.WriteLine($"  [시도 기록] {trialNew}건 추가 → {System.IO.Path.GetFileName(trialPath)}");
        // 수령 자급·공격력 순위 단계의 판정 내역 — 채택되지 않으면 빌드 로그가 버려지므로 여기서 찍는다
        foreach (var l in o2.GearLog.Where(x => x.StartsWith("[수령 자급]") || (x.StartsWith("[공격력 순위]") && (x.Contains("채택") || x.Contains("유지")))))
            Console.WriteLine("  " + l);
        // 고점 빌드는 저장 판정(Offer) 전에 떠 둔다 — 표본 판정이 저장 빌드를 되살리면서 DB 영웅의 전용장비를 바꿔 꽂는다.
        var peakSnap = peak != null ? Snap(o2, "고점") : null;
        if (stdSnap != null) { Offer(std, stdSnap, stdTotal, stdRank, Run(stdSnap)); found.Add(stdSnap); }
        if (peak != null)
        {
            var b = peakSnap;
            Offer(peak, b, o2.BestScore, o2.BestRankScore, Run(b));
            found.Add(b);
        }
    }

    // ── 교차 단계 (고점 경로): 지금까지의 탐색(이 프로필의 저장 빌드 + 시도 기록)이 남긴 영웅별 장비 묶음·구조를 최고 빌드에 끼워 본다 ──
    //   출발마다 다른 국소 최적에 멈추므로, 한 출발이 찾은 장비가 다른 출발의 구조에서 더 잘 맞는 일이 흔하다(토요일 16.82M → 17.00M).
    if (peak?.Best != null && !args.Contains("교차끔"))
    {
        var xr = CrossBuild(peak.Best, "자기", !args.Contains("쌍끔"));
        if (xr.Swaps > 0 && SiegeOptimizer.IsBetterBuild(xr.Total, xr.Rank, peak.BestTotal, peak.BestRank))
        {
            var xb = xr.Build;
            xb.Day = day; xb.Profile = profile; xb.Route = "고점";
            xb.Stages = (xb.Stages ?? new()).Append(new SiegeSavedBuild.StageDto
            {
                Name = "교차", Score = Math.Round(xr.Total), RankScore = Math.Round(xr.Rank), Deaths = xr.Deaths,
                Order = string.Join(",", xb.Heroes.OrderBy(h => h.Slot).Select(h => h.Name)),
            }).ToList();
            Offer(peak, xb, xr.Total, xr.Rank, new SiegeSavedBuild.RunDto
            {
                StartOrder = "교차 ← " + (peak.Best.StartOrder ?? "?"), FinalOrder = string.Join(",", xb.Heroes.OrderBy(h => h.Slot).Select(h => h.Name)),
                Score = Math.Round(xr.Total), RankScore = Math.Round(xr.Rank), Deaths = xr.Deaths, Minutes = 0, At = xb.SavedAt, EngineHash = engineHash,
            });
        }
    }
}

// ── 3) 리포트 (경로별: 최고 빌드를 되살려 재현 확인) ──
string SetStr(SiegeSavedBuild.HeroDto h) => string.Join("+", h.Gear.GroupBy(g => g.Set ?? "-").OrderByDescending(g => g.Count()).ThenBy(g => g.Key).Select(g => $"{g.Key}{g.Count()}"));
string MainStr(SiegeSavedBuild.HeroDto h) => string.Join("/", h.Gear.Select(g => g.Main));
Dictionary<string, int> SubSum(SiegeSavedBuild.HeroDto h) => h.Gear.SelectMany(g => g.Subs).GroupBy(s => s.Stat).ToDictionary(g => g.Key, g => g.Sum(s => s.Tier));
string AccStr(SiegeSavedBuild.HeroDto h) => h.Accessory == null ? "-" : $"{h.Accessory.Grade}성 {h.Accessory.Ring ?? h.Accessory.Main}/{h.Accessory.Sub ?? "-"}";
string ExStr(SiegeSavedBuild.HeroDto h) => h.Exclusive == null || h.Exclusive.Tuning.Count == 0 ? "-" : string.Join(",", h.Exclusive.Tuning.Select(t => $"{t.Option}({t.Grade})"));
string OrderOf(SiegeSavedBuild b) => string.Join(" · ", b.Heroes.OrderBy(h => h.Slot).Select(h => h.Name));

// 정석 빌드에서 고점 빌드로 가려면 무엇을 손봐야 하는지 (자리 순서 · 영웅별 장비 차이)
List<string> DiffLines(SiegeSavedBuild a, SiegeSavedBuild b)
{
    var lines = new List<string>();
    if (a.Formation != b.Formation) lines.Add($"진형: {a.Formation} → {b.Formation}");
    if (OrderOf(a) != OrderOf(b)) lines.Add($"진형 번호 순(=같은 속공일 때 행동 순서): {OrderOf(a)} → {OrderOf(b)}");
    if (!a.BackRow.OrderBy(x => x).SequenceEqual(b.BackRow.OrderBy(x => x))) lines.Add($"후열: {string.Join(",", a.BackRow)} → {string.Join(",", b.BackRow)}");
    foreach (var hb in b.Heroes.OrderBy(h => h.Slot))
    {
        var ha = a.Heroes.FirstOrDefault(h => h.Id == hb.Id);
        if (ha == null) continue;
        var d = new List<string>();
        if (SetStr(ha) != SetStr(hb)) d.Add($"세트 {SetStr(ha)} → {SetStr(hb)}");
        if (MainStr(ha) != MainStr(hb)) d.Add($"메인옵 {MainStr(ha)} → {MainStr(hb)}");
        var sa = SubSum(ha); var sb2 = SubSum(hb);
        var subDiff = sa.Keys.Union(sb2.Keys).Select(k => (K: k, A: sa.GetValueOrDefault(k), B: sb2.GetValueOrDefault(k))).Where(x => x.A != x.B)
            .OrderByDescending(x => x.B - x.A).Select(x => $"{x.K} {x.A}→{x.B}티어").ToList();
        if (subDiff.Count > 0) d.Add("부옵 " + string.Join(", ", subDiff));
        if (AccStr(ha) != AccStr(hb)) d.Add($"장신구 {AccStr(ha)} → {AccStr(hb)}");
        if (ExStr(ha) != ExStr(hb)) d.Add($"전용장비 {ExStr(ha)} → {ExStr(hb)}");
        if (d.Count > 0) lines.Add($"[{hb.Name}] " + string.Join(" · ", d));
    }
    bool sameRot = a.Rotation.Count == b.Rotation.Count && a.Rotation.Zip(b.Rotation, (x, y) => x.Hold == y.Hold && x.Hero == y.Hero && x.Skill == y.Skill).All(x => x);
    if (!sameRot) lines.Add("스킬 순서가 다름 (각 빌드의 스킬 순서 참조)");
    if (lines.Count == 0) lines.Add("차이 없음 — 이 팀은 정석 빌드가 곧 고점 빌드입니다.");
    return lines;
}

(string Summary, bool Reproduced) Report(Slot slot, Slot other)
{
    var best = slot.Best;
    var fin = Evaluate(best);
    bool reproduced = Math.Abs(fin.Res.TotalScore - slot.BestTotal) < 1.0;
    SiegeBattleConfig RepCfg() => new SiegeBattleConfig
    {
        AllyParty = fin.Party, FormationName = best.Formation, SiegeStage = stage,
        AllyPet = pet, PetStar = 6, PetEnhance = 3, PetOptionAtkRate = PETPOT, MaxTurns = 70,
        RotationPlan = fin.Plan, AllyDeathPenalty = penalty, RecordFeasibility = true, InGameBuffTargeting = ingame,
        DiagAlliesImmortal = immortalSearch || args.Contains("불사재생"),   // 불사탐색 프로필은 리포트·턴로그도 같은 조건으로 재생
        EnemyCooldownFromCastStart = args.Contains("적쿨시작"), EnemySkill1CooldownFromCastStart = !args.Contains("적1쿨완료"),
        DiagForceCritWeak = args.Contains("전부치명"),   // [진단] 리포트·턴로그를 치명·약점이 전부 터진 판으로 재생(인게임 치명 숫자와 대조용)
        DebuffOverwriteOnlyIfLower = !args.Contains("디버프옛규칙"), DebuffEqualValueRefreshes = args.Contains("동률갱신"),
    };
    var rep = new SiegeBattleSimulator(777).Simulate(RepCfg());
    var bcfg = new BattleConfig { AllyParty = fin.Party, AllyPet = pet, PetStar = 6, PetEnhance = 3, PetOptionAtkRate = PETPOT, FormationName = best.Formation };
    var bsim = new BattleSimulator();
    var sb = new StringBuilder();
    sb.AppendLine($"════════ {day} 공성전 빌드 [{slot.Name} 경로] — {profile} · 타게팅 {(ingame ? "인게임(현재 공격력)" : "DW")} ════════");
    sb.AppendLine(slot.Route == SiegeSearchRoute.Standard
        ? "정석 경로: 속공 순서·공격력 순위를 맞추려고 템 옵션을 따로 손보지 않는 빌드 (기본 탐색 + 로테 다듬기 + 생존 보강)"
        : "고점 경로: 공격력 순위(버프·쿨감 수령자)·행동 순서·속공 선행까지 손본 빌드");
    sb.AppendLine($"[저장] {best.SavedAt} · engineHash={best.EngineHash} · git={best.GitCommit} · 탐색 {best.SearchMinutes:F1}분 · 출발 순서 {best.StartOrder}");
    sb.AppendLine($"보스: {stage.Name}");
    sb.AppendLine($"총점: {fin.Res.TotalScore:N0} (랭크 {fin.Res.RankScore:N0}) · {rep.RoundsCleared}R 클리어 · 사망 {rep.Deaths.Count}"
        + (rep.Deaths.Count > 0 ? " (" + string.Join(", ", rep.Deaths.Select(d => $"T{d.Turn} {d.AllyName}←{d.Cause} · 남은 스킬턴 {d.AllySkillTurnsLeft}")) + ")" : ""));
    if (judgeN > 0)
        sb.AppendLine($"추첨 평균({JUDGE_FINAL}판): {SiegeOptimizer.SampleMean(MakeCfg(fin.Party, null), fin.Party, best.Formation, fin.Plan, JUDGE_FINAL):N0}"
            + " — 치명·약점·단일 타격 대상을 실제로 추첨한 판의 평균. 이 요일은 이 값으로 빌드를 고릅니다("
            + (evalSampled ? $"총점은 추첨 {evalSeeds}판 평균" : "총점은 기댓값 판") + ").");
    if (other?.Best != null)
        sb.AppendLine($"{other.Name} 경로 저장 빌드: {other.BestTotal:N0} ({slot.Name} 대비 {Gap(other.BestTotal, fin.Res.TotalScore)})");
    double? tgt = slot.Route == SiegeSearchRoute.Peak ? target ?? best.TargetScore : null;
    if (tgt != null)
    {
        double diff = fin.Res.TotalScore - tgt.Value;
        sb.AppendLine($"유저 최고점: {tgt:N0} → 탐색 최고 {fin.Res.TotalScore:N0} ({Gap(fin.Res.TotalScore, tgt.Value)}, {diff:+#,0;-#,0})");
        var hit = best.Stages.FirstOrDefault(s => s.Score >= tgt.Value);
        if (diff >= 0 && hit != null)
            sb.AppendLine(hit.Standard
                ? $"  ▶ 유저 최고점은 정석 경로('{hit.Name}' 단계)만으로 나옵니다. 고점 경로는 그보다 {Gap(fin.Res.TotalScore, tgt.Value)} 높습니다."
                : $"  ▶ 유저 최고점은 '{hit.Name}' 단계에서 처음 넘습니다 — 그 단계까지의 손질이 들어간 빌드로 보이며, 끝까지 손보면 {Gap(fin.Res.TotalScore, tgt.Value)} 더 낼 수 있습니다.");
        else if (diff >= 0)
            sb.AppendLine("  ▶ 저장된 빌드가 유저 최고점보다 높습니다.");
        else if (rep.CoopStdDev > 0 && -diff <= 3 * rep.CoopStdDev)
            sb.AppendLine($"  ▶ 기댓값으로는 미달이지만 협공 운으로 닿는 범위입니다 — 이 빌드에서 협공이 +{-diff / rep.CoopStdDev:0.0}σ 터진 판(약 {OneIn(-diff / rep.CoopStdDev)}판 중 1판)의 점수입니다.");
        else
            sb.AppendLine("  ▶ 미달 — 운(협공)으로도 설명되지 않는 차이입니다. 출발 순서를 늘려 더 탐색하거나(출발=N), 미모델 요소를 확인해야 합니다.");
    }
    if (rep.CoopJudgments > 0 && rep.CoopStdDev > 0)
    {
        // 시뮬 점수는 협공을 기댓값으로 넣은 값 — 실제 한 판은 협공이 몇 번 터지느냐로 흔들린다(유저 최고점은 잘 터진 판).
        double total = fin.Res.TotalScore, sd = rep.CoopStdDev;
        sb.AppendLine($"협공 운: 판정 {rep.CoopJudgments}회 · 기대 발동 {rep.CoopExpectedProcs:F1}회 · 협공 기댓값 {rep.CoopExpectedDamage:N0} (총점의 {rep.CoopExpectedDamage / total * 100:F1}%)");
        sb.AppendLine($"  한 판의 흔들림 1σ = ±{sd:N0} ({sd / total * 100:F1}%) → 잘 터진 판 +1σ {total + sd:N0} · +2σ {total + 2 * sd:N0} · +3σ {total + 3 * sd:N0}");
    }
    {
        // 턴제 버프 증가(쥬리 「신의 저울」: 자신의 모든 공격 3회마다 자신의 턴제 버프 +1턴) — 몇 번, 어떤 버프가 늘었는지
        var ext = rep.TurnLogs.Where(l => l.SkillName == "턴제 버프 증가").ToList();
        if (noExtend) sb.AppendLine("턴제 버프 증가: [진단] 꺼 둔 상태로 재생한 점수입니다.");
        else if (ext.Count > 0)
        {
            sb.AppendLine($"턴제 버프 증가: {ext.Count}회 (" + string.Join(", ", ext.GroupBy(l => l.ActorName).Select(g => $"{g.Key} {g.Count()}회")) + ")");
            foreach (var l in ext) sb.AppendLine($"  T{l.Turn} {l.ActorName}: {l.Description}");
        }
    }
    sb.AppendLine($"진형: {best.Formation} / 후열: {string.Join(",", best.BackRow)}");
    sb.AppendLine("자리: " + string.Join(" · ", fin.Party.Select((p, i) => $"{i + 1}.{p.Character.Name}({(p.IsBackPosition ? "후열" : "전열")})")));
    if (best.Stages.Count > 0)
    {
        sb.AppendLine();
        sb.AppendLine("──── 탐색 단계별 점수 ────");
        bool lineDrawn = false;
        foreach (var s in best.Stages)
        {
            if (!s.Standard && !lineDrawn) { sb.AppendLine("  ─ 여기까지 정석 / 아래는 고점 경로 전용 ─"); lineDrawn = true; }
            sb.AppendLine($"  {s.Name}: {s.Score:N0} (사망 {s.Deaths})" + (tgt != null ? $" · 유저 대비 {Gap(s.Score, tgt.Value)}" : "") + $" · 순서 {s.Order}");
        }
    }
    if (slot.Route == SiegeSearchRoute.Peak && other?.Best != null)
    {
        sb.AppendLine();
        sb.AppendLine("──── 정석 빌드에서 손봐야 하는 것 ────");
        foreach (var l in DiffLines(other.Best, best)) sb.AppendLine("  " + l);
    }
    sb.AppendLine();
    sb.AppendLine("──── 캐릭터별 기여 ────");
    foreach (var c in rep.CharacterResults.OrderByDescending(c => c.TotalDamage))
        sb.AppendLine($"  {c.CharacterName}: {c.TotalDamage:N0} ({c.DamageShare:F1}%)");
    sb.AppendLine();
    sb.AppendLine("──── 생존 여유 (피격 직후 최저 HP% · 치명 넘김 = 부활/불사/권능으로 넘긴 횟수) ────");
    foreach (var c in rep.CharacterResults)
        sb.AppendLine($"  {c.CharacterName}: {(c.Died ? "사망" : $"최저 HP {c.MinHpPct:F0}%")}{(c.LethalSaves > 0 ? $" · 치명 넘김 {c.LethalSaves}" : "")}");
    // 사망 영향 (유저 2026-12-01) — 사망은 영웅마다 뜻이 다르다. 죽는 영웅마다 같은 스킬 순서로 다시 돌려
    //   ① 안 죽었다면(그 영웅만 불사) 점수가 얼마나 오르는지 = 이 사망이 깎은 점수(딜 기여 + 패시브 버프·면역 갱신 상실),
    //   ② 더 일찍 치명타를 맞았다면(4·8·16턴 앞) 얼마나 더 깎이는지 = 사망 시점이 흔들릴 때의 위험
    //   을 잰다. ①이 작으면 그 사망은 방어 옵션의 근거가 아니고, 크면 권능 반지 → 생존 장비 순으로 손볼 대상이다.
    if (rep.Deaths.Count > 0 && !(immortalSearch || args.Contains("불사재생")))
    {
        sb.AppendLine();
        sb.AppendLine("──── 사망 영향 (같은 스킬 순서 재생 · 안 죽었다면 = 그 영웅만 불사 / 일찍 = 그 턴에 치명타를 한 번 더 맞음) ────");
        double thrD = rep.TotalScore * 0.003;
        if (Math.Abs(rep.TotalScore - fin.Res.TotalScore) >= 1.0)
            sb.AppendLine($"  (여러 시드 평균으로 고르는 요일 — 아래는 재생 한 판(시드 777, {rep.TotalScore:N0}) 기준의 차이)");
        sb.AppendLine("  ※ '안 죽었다면'은 그 영웅이 피해를 아예 안 받는 가정이라, 공격력 순위·부활 발동 효과처럼 죽어야 바뀌는 것도 같이 사라진다.");
        foreach (var d in rep.Deaths)
        {
            double shareD = rep.CharacterResults.FirstOrDefault(c => c.CharacterName == d.AllyName)?.DamageShare ?? 0;
            var cfA = RepCfg(); cfA.DiagImmortalAllies = new HashSet<string> { d.AllyName };
            var rA = new SiegeBattleSimulator(777).Simulate(cfA);
            double dA = rA.TotalScore - rep.TotalScore;
            string verdict = dA > thrD ? "사망이 점수를 깎는다 → 권능 반지부터, 모자라면 생존 장비"
                : dA < -thrD ? "죽는 쪽이 점수가 높다 → 살릴 이유 없음"
                : "사망 영향 없음 → 방어 옵션을 챙길 근거가 아님";
            sb.AppendLine($"  {d.AllyName}: T{d.Turn} 사망({d.Cause}) · 남은 아군 스킬턴 {d.AllySkillTurnsLeft} · 딜 비중 {shareD:F1}%");
            sb.AppendLine($"    안 죽었다면 {rA.TotalScore:N0} ({dA:+#,0;-#,0}, {(rep.TotalScore > 0 ? dA / rep.TotalScore * 100 : 0):+0.0;-0.0}%) — {verdict}");
            var early = new List<string>();
            foreach (int back in new[] { 4, 8, 16 })
            {
                int ft = d.Turn - back; if (ft < 1) continue;
                var cfE = RepCfg(); cfE.DiagForceLethal = new List<(string Name, int Turn)> { (d.AllyName, ft) };
                var rE = new SiegeBattleSimulator(777).Simulate(cfE);
                var dE = rE.Deaths.LastOrDefault(x => x.AllyName == d.AllyName);
                early.Add($"T{ft}에 {rE.TotalScore - rep.TotalScore:+#,0;-#,0}{(dE != null ? $" (T{dE.Turn} 사망)" : " (생존)")}");
            }
            if (early.Count > 0) sb.AppendLine($"    일찍 치명타를 맞는다면: {string.Join(" / ", early)}");
        }
        if (rep.Deaths.Count > 1)
        {
            var cfAll = RepCfg(); cfAll.DiagImmortalAllies = rep.Deaths.Select(d => d.AllyName).ToHashSet();
            var rAll = new SiegeBattleSimulator(777).Simulate(cfAll);
            sb.AppendLine($"  전원 안 죽었다면 {rAll.TotalScore:N0} ({rAll.TotalScore - rep.TotalScore:+#,0;-#,0})");
        }
    }
    sb.AppendLine();
    sb.AppendLine("──── 공격력 · 속공 · 치명/약점 (전투 시작 시점 — 상시 패시브 포함, 턴제 버프 제외) ────");
    for (int i = 0; i < fin.Party.Count; i++)
    {
        var st = bsim.InitializeCharacterState(bcfg, fin.Party[i], i);
        var ds = st.DisplayStats;
        sb.AppendLine($"  {fin.Party[i].Character.Name}: 공격력 {st.FinalAtk:N0} · 속공 {st.FinalSpd:N0} · 치확 {ds.Cri:0.#}% · 치피 {ds.Cri_Dmg:0.#}% · 약확 {ds.Wek:0.#}% · 약피 {ds.Wek_Dmg:0.#}%");
    }
    sb.AppendLine();
    sb.AppendLine("──── 장비로 맞춘 치명/약점 (영웅 기본 + 초월 + 세트 + 장비 4부위 — 장신구·전용장비·패시브·버프 제외) ────");
    foreach (var bc in fin.Party)
    {
        var gs = new GameDamageCalculator.Services.StatCalculator().GearOnlyCritWeak(bc.Character, bc.TranscendLevel, bc.Equipment);
        sb.AppendLine($"  {bc.Character.Name}: 치확 {gs.Cri:0.#}% · 치피 {gs.Cri_Dmg:0.#}% · 약확 {gs.Wek:0.#}% · 약피 {gs.Wek_Dmg:0.#}%");
    }
    sb.AppendLine();
    sb.AppendLine("──── 장비 ────");
    foreach (var bc in fin.Party)
    {
        var lo = bc.Equipment;
        sb.AppendLine($"[{bc.Character.Name}] 세트 {string.Join("+", lo.GetActiveSets().Select(x => $"{x.SetName}{x.PieceCount}"))}");
        foreach (var e in lo.GetEquipments())
            sb.AppendLine($"  {e.Name}: 메인 {e.MainStatName} {e.MainStatValue} | 부옵 {string.Join(", ", e.SubSlots.Where(x => !string.IsNullOrEmpty(x.StatName)).Select(x => $"{x.StatName} {x.DisplayValue}({x.Tier}티어)"))}");
        if (lo.Accessory != null) sb.AppendLine($"  장신구: {lo.Accessory.Grade}성 {lo.Accessory.RingName ?? lo.Accessory.MainOption} / 부 {lo.Accessory.SubOption ?? "-"}");
        var ex = bc.Character.ExclusiveWeapon;
        if (ex != null && ex.Tuning.Count > 0) sb.AppendLine($"  전용장비: {string.Join(", ", ex.Tuning.Select(t => $"{t.Option}({t.Grade})"))}");
    }
    sb.AppendLine();
    sb.AppendLine("──── 스킬 순서 ────");
    foreach (var f in rep.Feasibility.Where(f => f.Reached))
    {
        string status = f.Hold ? "홀드" : f.IsAuto ? "자동" : f.ExecutedAsPlanned ? (f.CooldownGated ? $"여유 {f.Slack:F1}s" : "첫 시전") : $"폴백({f.FallbackReason})";
        var anno = new List<string>();
        if (f.BuffTargets != null && f.BuffTargets.Count > 0) anno.Add($"버프[{string.Join(",", f.BuffTargets)}]");
        if (f.DebuffTargets != null && f.DebuffTargets.Count > 0) anno.Add($"디버프[{string.Join(",", f.DebuffTargets)}]");
        if (f.DispelTargets != null && f.DispelTargets.Count > 0) anno.Add($"해제[{string.Join(",", f.DispelTargets)}]");
        string act = f.Hold ? "(홀드)" : $"{f.HeroName} → {f.SkillName}" + (anno.Count > 0 ? " " + string.Join(" ", anno) : "");
        sb.AppendLine($"  {f.StepIndex + 1,2}. T{f.Turn,2} {f.Elapsed,4:F0}s  {act}  [{status}]");
    }
    if (slot.History.Count > 0)
    {
        sb.AppendLine();
        sb.AppendLine("──── 탐색 기록 (출발 순서별) ────");
        foreach (var h in slot.History)
            sb.AppendLine($"  {h.At}  출발 {h.StartOrder} → {h.Score:N0} (사망 {h.Deaths}) · 최종 순서 {h.FinalOrder} · {h.Minutes:F1}분" + (h.EngineHash == engineHash ? "" : " · 이전 엔진"));
    }
    string summary = sb.ToString();
    if (best.Log != null && best.Log.Count > 0)
    {
        sb.AppendLine();
        sb.AppendLine("──── 탐색 로그 ────");
        foreach (var l in best.Log) sb.AppendLine("  " + l);
    }
    if (!loadOnly) System.IO.File.WriteAllText(System.IO.Path.ChangeExtension(slot.Path, ".txt"), sb.ToString(), new UTF8Encoding(true));
    if (turnLog)
    {
        var tl = new StringBuilder(summary);
        // 생존 여유 — 영웅별 피격 직후 최저 HP(시점·원인)와 무효화·부활로 넘긴 횟수. 인게임 검증 전에 얇은 여유를 먼저 본다.
        tl.AppendLine();
        tl.AppendLine("──── 생존 여유 (피격 직후 최저 HP) ────");
        var hpRx = new System.Text.RegularExpressions.Regex(@"→ (\S+?): [\d,]+(?: \((\S+?)\))? \(HP ([\d,]+)/([\d,]+)\)");
        var low = new Dictionary<string, (double Pct, int Turn, string Cause, int Hits)>();
        var saved = new Dictionary<string, List<string>>();
        foreach (var l in rep.TurnLogs.Where(l => !l.IsAlly))
        {
            var m = hpRx.Match(l.Description ?? "");
            if (m.Success)
            {
                string who = m.Groups[1].Value;
                double pct = 100.0 * double.Parse(m.Groups[3].Value.Replace(",", "")) / double.Parse(m.Groups[4].Value.Replace(",", ""));
                var cur = low.TryGetValue(who, out var c) ? c : (Pct: 101.0, Turn: 0, Cause: "", Hits: 0);
                // 부활·권능 등으로 넘긴 치명타는 HP가 다시 차므로 최저값이 아니라 "넘김" 목록에 따로 적는다
                if (m.Groups[2].Success)
                {
                    if (!saved.TryGetValue(who, out var sl)) saved[who] = sl = new List<string>();
                    sl.Add($"T{l.Turn} {m.Groups[2].Value}({l.ActorName} {l.SkillName})");
                    low[who] = (cur.Pct, cur.Turn, cur.Cause, cur.Hits + 1);
                }
                else low[who] = pct < cur.Pct ? (pct, l.Turn, $"{l.ActorName} {l.SkillName}", cur.Hits + 1) : (cur.Pct, cur.Turn, cur.Cause, cur.Hits + 1);
            }
        }
        var nulls = rep.TurnLogs.Where(l => !l.IsAlly && l.SkillName == "피해 무효화")
            .GroupBy(l => (l.Description ?? "").Split(' ')[0]).ToDictionary(g => g.Key, g => g.Count());
        foreach (var name in low.Keys.Union(nulls.Keys).Union(saved.Keys))
        {
            var parts = new List<string>();
            if (low.TryGetValue(name, out var v) && v.Pct <= 100) parts.Add($"최저 {v.Pct:F0}% (T{v.Turn} {v.Cause}) · 피격 {v.Hits}회");
            else if (low.ContainsKey(name)) parts.Add($"피격 {low[name].Hits}회");
            if (nulls.TryGetValue(name, out int nc)) parts.Add($"무효화 {nc}회");
            if (saved.TryGetValue(name, out var sv)) parts.Add("치명 넘김: " + string.Join(", ", sv));
            tl.AppendLine($"  {name}: {string.Join(" · ", parts)}");
        }
        tl.AppendLine();
        tl.AppendLine($"──── 턴별 행동 로그 (총 {rep.TurnLogs.Count}개) ────");
        foreach (var l in rep.TurnLogs)
            tl.AppendLine($"T{l.Turn,2} [{(l.IsAlly ? "아군" : "적 ")}] {l.ActorName} · {l.SkillName}: {l.Description}");
        string tlPath = System.IO.Path.ChangeExtension(slot.Path, null) + "_턴로그.txt";
        System.IO.File.WriteAllText(tlPath, tl.ToString(), new UTF8Encoding(true));
        Console.WriteLine($"[턴로그] {tlPath}");
    }
    return (summary, reproduced);
}

// 주 경로가 아닌 쪽(고점 탐색 때 함께 저장된 정석 빌드)은 파일만 쓰고, 콘솔에는 주 경로 요약을 보여 준다.
var secondary = primary == peak ? std : null;
if (secondary?.Best != null && !loadOnly)
{
    var r2 = Report(secondary, primary);
    Console.WriteLine($"[{secondary.Name} 빌드] {secondary.BestTotal:N0} · 점수 재현 {(r2.Reproduced ? "일치 ✓" : "불일치 ✗")} → {System.IO.Path.ChangeExtension(secondary.Path, ".txt")}");
}
if (primary.Best == null) { Console.WriteLine("저장된 빌드가 없습니다."); return; }
var r1 = Report(primary, primary == peak ? std : null);
Console.WriteLine();
Console.Write(r1.Summary);
Console.WriteLine($"점수 재현: {(r1.Reproduced ? "일치 ✓" : $"불일치 ✗ (기준 {primary.BestTotal:N0})")}");
if (!loadOnly) Console.WriteLine($"→ {primary.Path}\n→ {System.IO.Path.ChangeExtension(primary.Path, ".txt")}");

// 경로별 저장 슬롯 — 파일에 있던 빌드와 이번 실행에서 찾은 최고 빌드
class Slot
{
    public SiegeSearchRoute Route;
    public string Name;
    public string Path;
    public SiegeSavedBuild Saved;
    public SiegeSavedBuild Best;
    public double SavedTotal = double.NegativeInfinity, SavedRank = double.NegativeInfinity;
    public double BestTotal = double.NegativeInfinity, BestRank = double.NegativeInfinity;
    public double BestJudge = double.NaN;   // 표본 판정 점수(추첨 평균) — 필요할 때 한 번 잰다
    public bool BestIsNew;
    public List<SiegeSavedBuild.RunDto> History = new();
}
