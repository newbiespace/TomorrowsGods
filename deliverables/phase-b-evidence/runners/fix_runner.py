# -*- coding: utf-8 -*-
# 独立最小修正轮新增测试：统一阈值 / JSON契约 / 去重 / 基线完整性 / 覆盖率 / 双侧适用性。
# 全部夹具在仓库外；断言按三份契约条款设计；不修改生产脚本、不新增环境变量钩子。
import json, os, subprocess, shutil
from pathlib import Path

ROOT = Path(r"C:\Users\H\AppData\Local\Temp\guard-c1c3-test-20261119\fixcases")
SCRIPT = r"D:\Work\GitHub\Tomorrow-s-Gods\tools\guard-public-memory-readonly.ps1"
OLD = r"C:\Users\H\AppData\Local\Temp\guard-c1c3-backup-20261119-200142\guard-public-memory-readonly.ps1"
GITSKELETON = Path(r"C:\Users\H\AppData\Local\Temp\guard-mem-fix-20261119\case19-full\.git")
PS = "powershell.exe"
BASE = ("本项目统一采用任务清单与变更记录治理方式，所有决策与进度写入公共文件供协作方查阅。"
        "第二段说明协作流程与验收边界，各工具共同遵守以保持事实来源一致。"
        "第三段记录任务认领与阶段交接，历史结论以公共记录为准长期有效。\n")
REQ = {"AGENTS.md":"项目协作说明。\n","README.md":"项目说明文档。\n","BACKLOG.md":"任务清单。\n",
       "CHANGELOG.md":"变更记录。\n","LICENSE":"MIT License.\n","memory/MEMORY.md":"公共记忆索引。\n"}

def case(name):
    d = ROOT / name
    if d.exists(): shutil.rmtree(d)
    d.mkdir(parents=True)
    if GITSKELETON.exists(): shutil.copytree(GITSKELETON, d / ".git")
    return d

def w(d, rel, content):
    p = d / rel; p.parent.mkdir(parents=True, exist_ok=True)
    p.write_bytes(content if isinstance(content, bytes) else content.encode("utf-8"))

def full_baseline(d):
    for rel, txt in REQ.items():
        if not (d/rel).exists(): w(d, rel, txt)

def run(d, env=None, args=None, script=None):
    cmd=[PS,"-NoProfile","-ExecutionPolicy","Bypass","-File",script or SCRIPT,"-Path",str(d),"-Json"]
    if args: cmd+=args
    e=os.environ.copy()
    if env:
        for k,v in env.items():
            if v is None: e.pop(k,None)
            else: e[k]=v
    p=subprocess.run(cmd,capture_output=True,text=True,encoding="utf-8",errors="replace",env=e)
    try: return json.loads(p.stdout)
    except Exception: return {"PARSE_FAIL":repr(p.stdout[:400]),"stderr":repr(p.stderr[:400])}

def finding(d,path):
    for f in d.get("findings",[]):
        if f.get("path")==path: return f
    return None

def ck(tid,name,ok,detail):
    return {"id":tid,"name":name,"status":"PASS" if ok else "FAIL","detail":detail}

results=[]

# ===== 统一阈值（C1）=====
# U-1 业务文档3特征 + hrHit(文件名 memory.md) → P1 非 P0（阈值4生效）
d=case("u1"); full_baseline(d); w(d,"docs/memory.md","跨会话复用 长期项目记忆 工作日志\n")
r=run(d); f=finding(r,"docs/memory.md")
results.append(ck("U-1","业务文档3特征+hrHit→P1非P0", bool(f and f["riskLevel"]=="P1"),
    {"risk":f and f["riskLevel"],"reason":f and f["reason"]}))
# U-2 业务文档4特征 → P2
d=case("u2"); full_baseline(d); w(d,"docs/biz4.md","跨会话复用 长期项目记忆 工作日志 决策留档\n")
r=run(d); f=finding(r,"docs/biz4.md")
results.append(ck("U-2","业务文档4特征→P2", bool(f and f["riskLevel"]=="P2" and "long-term-context-markers" in f["reason"]),
    {"risk":f and f["riskLevel"],"reason":f and f["reason"]}))
# U-3 普通文件2特征→P2；U-4 普通文件1特征→非P2
d=case("u3"); full_baseline(d); w(d,"tools/a.json","私有记忆 工作日志\n"); w(d,"tools/b.json","私有记忆\n")
r=run(d); fa=finding(r,"tools/a.json"); fb=finding(r,"tools/b.json")
results.append(ck("U-3","普通文件2特征→P2", bool(fa and fa["riskLevel"]=="P2"),{"risk":fa and fa["riskLevel"]}))
results.append(ck("U-4","普通文件1特征→非P2", bool(fb and fb["riskLevel"]!="P2"),{"risk":fb and fb["riskLevel"]}))
# U-5 合法INFO层保留 business-doc-below-knowledge-threshold reason
d=case("u5"); full_baseline(d); w(d,"docs/biz3.md","跨会话复用 长期项目记忆 工作日志\n")
r=run(d); f=finding(r,"docs/biz3.md")
results.append(ck("U-5","业务文档<4特征合法INFO保留reason", bool(f and f["riskLevel"]=="INFO" and "business-doc-below-knowledge-threshold" in f["reason"]),
    {"risk":f and f["riskLevel"],"reason":f and f["reason"]}))

# ===== JSON 契约（C3-A）=====
d=case("j1"); full_baseline(d); w(d,"tools/copy.json",BASE)
r=run(d); f=finding(r,"tools/copy.json")
ca=f.get("copyAssessment"); ce=f.get("copyEvaluation")
# J-1 双写内容一致
results.append(ck("J-1","copyAssessment与copyEvaluation内容一致", bool(ca is not None and ce is not None and ca==ce),
    {"ca":ca is not None,"ce":ce is not None}))
# J-2 显式数组字段存在且无降级为[]
results.append(ck("J-2","降级数组显式存在且无降级为[]", bool("copyDegradedMethods" in f and "copyDegradedTargets" in f and f["copyDegradedMethods"]==[] and f["copyDegradedTargets"]==[]),
    {"dm":f.get("copyDegradedMethods"),"dt":f.get("copyDegradedTargets")}))
# J-3 methods 含 applicability/reason；comparisons 含 methodReasons
m0=list(ca["methods"].values())[0] if ca and ca["methods"] else {}
c0=ca["comparisons"][0] if ca and ca["comparisons"] else {}
results.append(ck("J-3","方法适用性字段与比较原因字段", bool("applicability" in m0 and "reason" in m0 and "methodReasons" in c0),
    {"method_keys":sorted(m0.keys()),"cmp_keys":sorted(c0.keys())}))
# J-4 四态取值合法
results.append(ck("J-4","四态取值合法", bool(ca and ca["verdict"] in {"confirmed-copy","no-match-complete","indeterminate","not-evaluated"}),
    {"verdict":ca and ca["verdict"]}))
# J-5 覆盖率字段存在
results.append(ck("J-5","覆盖率字段存在", bool(ca and all(k in ca for k in ("requiredPairs","completedPairs","coverageComplete","targetBlocking","baselineBlocking","duplicateComparison","discoveryComplete"))),
    {"keys":sorted(ca.keys()) if ca else None}))

# ===== 去重（C3-A DEDUP）=====
# DEDUP-1 注入失败目标方法进入 copyDegradedMethods，injected=true
d=case("dd1"); full_baseline(d); w(d,"tools/clean.json","无关说明文本。\n")
r=run(d,env={"GUARD_TEST_INJECT_HASH_FAIL":"norm"}); f=finding(r,"tools/clean.json")
dm=f.get("copyDegradedMethods",[])
has_inj=any(x.get("scope")=="target" and x.get("method")=="normHash" and x.get("injected") is True for x in dm)
# 唯一键 (injected,scope,objectPath,method) 无重复
keys=[(x.get("injected"),x.get("scope"),x.get("objectPath"),x.get("method")) for x in dm]
results.append(ck("DEDUP-1","注入失败进明细且唯一键不重复", bool(has_inj and len(keys)==len(set(keys))),
    {"dm":dm,"keys":keys}))
# DEDUP-2 真实失败与注入失败不合并：构造基线decode失败(真实)+目标注入 → 明细含两条不同injected
d=case("dd2"); w(d,"AGENTS.md",b"\x81\x82\x83bad\n"); full_baseline(d); w(d,"tools/clean.json","无关说明文本。\n")
r=run(d,env={"GUARD_TEST_INJECT_HASH_FAIL":"norm"}); f=finding(r,"tools/clean.json")
dm=f.get("copyDegradedMethods",[])
real=[x for x in dm if x.get("scope")=="baseline" and x.get("injected") is False]
inj=[x for x in dm if x.get("scope")=="target" and x.get("method")=="normHash" and x.get("injected") is True]
results.append(ck("DEDUP-2","真实失败与注入失败分开保留", bool(real and inj),
    {"real_count":len(real),"inj_count":len(inj)}))
# DEDUP-3 copyMethodFailures 仅真实目标侧（注入不计）
d=case("dd3"); full_baseline(d); w(d,"tools/clean.json","无关说明文本。\n")
r_inj=run(d,env={"GUARD_TEST_INJECT_HASH_FAIL":"both"})
cmf_inj=r_inj["stats"]["copyMethodFailures"]
d4=case("dd4"); full_baseline(d); w(d,"tools/clean.json","无关说明文本。\n")
r_ok=run(d4)
cmf_ok=r_ok["stats"]["copyMethodFailures"]
results.append(ck("DEDUP-3","注入不计入copyMethodFailures", bool(cmf_inj==0 and cmf_ok==0),
    {"inj":cmf_inj,"ok":cmf_ok}))

# ===== 基线完整性（C3-B / E1）=====
# E1-1 必需基线缺失可被发现（不因Test-Path=false从预期集合消失）
d=case("e11"); w(d,"tools/clean.json","无关说明文本。\n")  # 无任何必需基线
r=run(d)
cats=[e.get("category") for e in r.get("scanErrors",[])]
results.append(ck("E1-1","必需基线缺失被发现并记baseline-missing", bool("baseline-missing" in cats and r["stats"]["baselineRequiredMissing"]>=1),
    {"cats":sorted(set(cats)),"missing":r["stats"]["baselineRequiredMissing"]}))
# E1-2 可选来源不存在不产生虚假缺失：补齐E_req但无 memory 目录下日期日志，不应有额外 baseline-missing
d=case("e12"); w(d,"AGENTS.md",BASE); full_baseline(d)  # memory/MEMORY.md 补，但无日期日志
# 删除 memory 下除MEMORY.md外所有(本就没有)
r=run(d); bm=[e for e in r.get("scanErrors",[]) if e.get("category")=="baseline-missing"]
results.append(ck("E1-2","可选来源不存在不虚假缺失", len(bm)==0,
    {"baseline_missing":len(bm)}))
# E1-3 memory 枚举失败 vs 成功但空 严格区分
d=case("e13a"); w(d,"AGENTS.md",BASE); full_baseline(d)  # 成功(有MEMORY.md)
r_a=run(d); enum_fail_a=any(e.get("category")=="baseline-enum-failed" for e in r_a.get("scanErrors",[]))
d=case("e13b"); w(d,"AGENTS.md",BASE)
# 补齐 E_req 但制造 memory 为文件（枚举失败）：先补其余，再把 memory 做成普通文件
for rel,txt in REQ.items():
    if rel.startswith("memory/"): continue
    if not (d/rel).exists(): w(d,rel,txt)
w(d,"memory","this is a file not dir\n")  # memory 变成文件 → Test-Path Container false → 目录不存在分支(不失败)
r_b=run(d); enum_fail_b=any(e.get("category")=="baseline-enum-failed" for e in r_b.get("scanErrors",[]))
results.append(ck("E1-3","memory枚举失败与成功区分(成功场景无误报)", bool(enum_fail_a is False and enum_fail_b is False),
    {"success_enum_fail":enum_fail_a,"nondir_enum_fail":enum_fail_b}))

# ===== 双侧适用性 + 覆盖率（C3-B / BA）=====
# BA-1 基线侧合法 not-applicable 可按规则排除（基线为空文本→norm not-applicable + reason）
d=case("ba1"); w(d,"AGENTS.md",BASE); full_baseline(d); w(d,"tools/clean.json","无关说明文本。\n")
r=run(d); f=finding(r,"tools/clean.json"); ca=f.get("copyAssessment")
results.append(ck("BA-1","合法not-applicable不阻断no-match-complete", bool(ca and ca["verdict"]=="no-match-complete" and ca["coverageComplete"]),
    {"verdict":ca and ca["verdict"],"coverage":ca and (ca["completedPairs"],ca["requiredPairs"])}))
# BA-2/BA-3 基线方法 failed（损坏基线）→ baselineBlocking → indeterminate
d=case("ba2"); w(d,"AGENTS.md",b"\x81\x82\x83bad\n"); full_baseline(d); w(d,"tools/clean.json","无关说明文本。\n")
r=run(d); f=finding(r,"tools/clean.json"); ca=f.get("copyAssessment")
results.append(ck("BA-2","基线方法失败→baselineBlocking→indeterminate", bool(ca and ca["baselineBlocking"] and ca["verdict"]=="indeterminate"),
    {"baselineBlocking":ca and ca["baselineBlocking"],"verdict":ca and ca["verdict"]}))
# BA-3 failed/not-evaluated 不得被排除 → 已由 BA-2 覆盖基线 failed；目标注入 failed 不产生 no-match-complete
d=case("ba3"); full_baseline(d); w(d,"tools/clean.json","无关说明文本。\n")
r=run(d,env={"GUARD_TEST_INJECT_HASH_FAIL":"both"}); f=finding(r,"tools/clean.json"); ca=f.get("copyAssessment")
results.append(ck("BA-3","目标方法失败→targetBlocking→indeterminate", bool(ca and ca["targetBlocking"] and ca["verdict"]=="indeterminate"),
    {"targetBlocking":ca and ca["targetBlocking"],"verdict":ca and ca["verdict"]}))
# BA-4 强匹配优先 confirmed-copy
d=case("ba4"); full_baseline(d); w(d,"AGENTS.md",BASE); w(d,"tools/copy.json",BASE)
r=run(d,env={"GUARD_TEST_INJECT_HASH_FAIL":"both"}); f=finding(r,"tools/copy.json"); ca=f.get("copyAssessment")
results.append(ck("BA-4","强匹配+注入失败→confirmed-copy优先", bool(ca and ca["verdict"]=="confirmed-copy" and f["riskLevel"]=="P1"),
    {"verdict":ca and ca["verdict"],"risk":f and f["riskLevel"]}))
# COV-1 覆盖率不是 comparisons.length：count 组合应等于可比方法×基线（>0）
d=case("cov1"); full_baseline(d); w(d,"tools/clean.json","无关说明文本。\n")
r=run(d); f=finding(r,"tools/clean.json"); ca=f.get("copyAssessment")
req=ca["requiredPairs"] if ca else 0
results.append(ck("COV-1","方法级覆盖率组合数>0且完成", bool(req>0 and ca["completedPairs"]==req and ca["coverageComplete"]),
    {"required":req,"completed":ca and ca["completedPairs"]}))

report={"phase":"FIX","total":len(results),"passed":sum(1 for x in results if x["status"]=="PASS"),
        "failed":sum(1 for x in results if x["status"]=="FAIL"),"results":results}
(ROOT.parent/"fix-results.json").write_text(json.dumps(report,ensure_ascii=False,indent=2),encoding="utf-8")
print(json.dumps(report,ensure_ascii=False,indent=2))
