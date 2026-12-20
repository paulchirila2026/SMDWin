import json,re,zipfile,sys
from pathlib import Path
archive=zipfile.ZipFile(sys.argv[1])
rev='ef7e601b78875a931a4ad9fa1ccce7000f3e5ecf'
if archive.comment.decode()!=rev:raise ValueError('Expected BuildCores '+rev)
out=[]
for file in sorted(archive.namelist()):
 m=re.search(r'/open-db/(RAM|GPU|Storage)/[^/]+\.json$',file)
 if not m:continue
 c=m[1].lower()
 x=json.loads(archive.read(file));meta=x.get('metadata') or {}
 mpns=sorted({str(j['value']).strip() for j in (x.get('identifiers') or {}).get('identifiers',[]) if j.get('type')=='mpn' and j.get('value')})
 mpns=[s for s in mpns if 5<=len(s)<=70 and re.search('[a-zA-Z]',s) and re.search('[0-9]',s) and not re.fullmatch('[a-fA-F0-9-]{36}',s)]
 r=dict(category=c,name=meta.get('name'),manufacturer=meta.get('manufacturer'),series=meta.get('series'),mpn=mpns,source=x['opendb_id'])
 if not r['name']:continue
 cols={'ram':'ram_type form_factor profile_support speed:speed_mt_s capacity:capacity_gb timings voltage:voltage_v cas_latency registered ecc','gpu':'chipset chipset_manufacturer core_count core_base_clock:core_base_clock_mhz core_boost_clock:core_boost_clock_mhz memory:memory_gb memory_type effective_memory_clock:effective_memory_rate memory_bus:memory_bus_bits interface tdp:tdp_w cooling power_connectors video_outputs','storage':'storage_type capacity:capacity_gb nvme interface form_factor'}[c]
 for s in cols.split():
  k=s.split(':')[0];v=x.get(k)
  if v is not None and v!='' and v!=[] and v!={} and (v!=0 or k=='nvme'):r[s.split(':')[-1]]=v
 if c=='ram':
  r.update(modules_qty=x['modules']['quantity'],module_capacity_gb=x['modules']['capacity_gb'])
  v=r.get('voltage_v')
  if v is not None and not (isinstance(v,(float,int)) and 0.6<=v<=3.5):del r['voltage_v']
 out.append({k:v for k,v in r.items() if v not in (None,'',[])})
(Path(__file__).parent/'Surse/opendb.json').write_text(json.dumps(out,ensure_ascii=False,separators=(',',':')),encoding='utf-8')
