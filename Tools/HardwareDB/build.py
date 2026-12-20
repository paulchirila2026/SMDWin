"""Offline build for SMD Win. Requires Python 3.10+ and SQLite JSON support."""
import re,csv,json,sqlite3,collections,hashlib
from pathlib import Path
root=Path(__file__).resolve().parent
src=root/'Surse'
dest=root/'Data/HardwareDB'
def dump(x):return json.dumps(x,ensure_ascii=False,separators=(',',':'),allow_nan=False)
def clean(x):return {k:v for k,v in x.items() if v not in (None,'',[],{})}
def key(s):return re.sub('[^A-Z0-9]','',re.sub(r'\((R|TM|C)\)','',s.upper()))
def number(s,unit='',lo=0,hi=10000):
 m=re.fullmatch(r'(?:up to\s+)?([0-9]+(?:[.,][0-9]+)?)\s*'+unit,str(s or '').strip(),re.I)
 if m:
  n=float(m[1].replace(',','.'))
  if lo<n<=hi:return int(n) if n.is_integer() else n
def cpu(x,k,i):
 intel=k=='intel'
 get=lambda a,b:x.get(a if intel else b,'')
 name=get('CpuName','Name').strip()
 tj=get('TJUNCTION','Max. Operating Temperature (Tjmax)')
 fields={'name':name,'manufacturer':'Intel' if intel else 'AMD','source':k+':'+str(i),'source_url':x.get('SourceUrl'),'cpu_id':x.get('CpuId'),'series':get('Product Collection','Series'),'socket':get('Sockets Supported','CPU Socket'),'launch':x.get('Launch Date'),'memory':get('Memory Types','System Memory Type'),'igpu':get('GPU Name‡','Graphics Model'),'cache':get('Cache','L3 Cache'),'config_tdp':x.get('AMD Configurable TDP (cTDP)')}
 for a,b in {'cores':get('Total Cores','# of CPU Cores'),'threads':get('Total Threads','# of Threads'),'p_cores':x.get('# of Performance-cores'),'e_cores':x.get('# of Efficient-cores'),'lp_e_cores':x.get('# of Low Power Efficient-cores')}.items():
  fields[a]=number(b,hi=2048)
 for a,b in {'tjmax_c':tj,'max_operating_c':x.get('Max Operating Temperature'),'tcase_c':x.get('TCASE'),'tvb_c':x.get('Intel® Thermal Velocity Boost Temperature')}.items():fields[a]=number(b,r'(?:°?\s*C)?',30,125)
 for a,b in {'tdp_w':get('TDP','Default TDP'),'base_power_w':x.get('Processor Base Power'),'turbo_power_w':x.get('Maximum Turbo Power'),'ctdp_up_w':x.get('Configurable TDP-up'),'ctdp_down_w':x.get('Configurable TDP-down')}.items():fields[a]=number(b,'W',0,1200)
 for a,b in {'base_ghz':get('Processor Base Frequency','Base Clock'),'boost_ghz':get('Max Turbo Frequency','Max. Boost Clock'),'p_base_ghz':x.get('Performance-core Base Frequency'),'p_boost_ghz':x.get('Performance-core Max Turbo Frequency'),'e_base_ghz':x.get('Efficient-core Base Frequency'),'e_boost_ghz':x.get('Efficient-core Max Turbo Frequency'),'burst_ghz':x.get('Burst Frequency')}.items():fields[a]=number(b,'GHz',0,9)
 # Key retains the suffix, AI, Ultra, PRO, mobile and X3D variants.
 n=name.replace('®','').replace('™','').upper()
 n=re.sub(r'^\d+(ST|ND|RD|TH) GEN\s+','',n)
 n=re.split(r'\s+W/\s+|\s+@|\s+\d+[- ]CORE\b',n)[0]
 n=re.sub(r'\b(PROCESSOR|CPU)\b',' ',n)
 n=re.split(r'\s+WITH\s+|\s+APU\b|\s+\(OEM ONLY\)',n)[0]
 n=re.sub(r'^(INTEL|AMD)\s+','',n)
 fields['alias']=key(n)
 return clean(fields)
def readcpu():
 for k in ('amd','intel'):
  with (src/f'felixsteinke-{k}-cpus.csv').open(encoding='utf-8-sig',newline='') as f:
   for i,x in enumerate(csv.DictReader(f),1):yield cpu(x,k,i)
rows=list(readcpu())
groups=collections.defaultdict(list)
for r in rows:
 if r.get('alias') and re.search('[0-9]',r['alias']):groups[r['alias']].append(r)
profiles=[]
conflicts={}
for alias,g in sorted(groups.items()):
 p={k:v for k,v in g[0].items() if all(x.get(k)==v for x in g)}
 p.update(name=g[0]['name'],source=','.join(x['source'] for x in g))
 if len(g)>1:conflicts[alias]=sorted(set().union(*g)-set(p))
 profiles.append(p)
print('CPU',len(rows),len(profiles),{k:sum(k in r for r in profiles) for k in ('tjmax_c','max_operating_c','turbo_power_w','boost_ghz','tdp_w')})
(src/'cpu_conflicts.json').write_text(dump(conflicts),encoding='utf-8')
extra=json.loads((src/'opendb.json').read_text(encoding='utf-8'))
reference=json.loads((src/'manufacturer.json').read_text(encoding='utf-8'))
for name,ls in [('cpu_profiles',profiles),('component_profiles',extra),('manufacturer_profiles',reference)]:
 (dest/(name+'.json')).write_text(dump(ls),encoding='utf-8')
path=root/'SMDWin-Hardware.sqlite'
tmp=path.with_suffix('.tmp')
if tmp.exists():tmp.unlink()
db=sqlite3.connect(tmp)
db.executescript('''PRAGMA user_version=1;
CREATE TABLE records(id INTEGER PRIMARY KEY, category TEXT NOT NULL,origin TEXT NOT NULL,name TEXT NOT NULL, data TEXT NOT NULL CHECK(json_valid(data)));
CREATE INDEX by_type ON records(category,origin);
CREATE TABLE aliases(category TEXT,alias TEXT,kind TEXT,record_id INTEGER REFERENCES records(id),PRIMARY KEY(category,alias,kind,record_id));
CREATE VIEW exact_aliases AS SELECT category,alias,kind,min(record_id) AS record_id FROM aliases GROUP BY category,alias,kind HAVING count(*)=1;
CREATE VIEW counts AS SELECT category,origin,count(*) AS rows FROM records GROUP BY category,origin;
''')
def add(k,origin,x,aliases):
 i=db.execute('INSERT INTO records(category,origin,name,data) values(?,?,?,?)',(k,origin,x.get('name') or '',dump(x))).lastrowid
 for kind,v in aliases:
  if v and key(v):db.execute('INSERT OR IGNORE INTO aliases VALUES(?,?,?,?)',(k,key(v),kind,i))
for cat in ('cpu','gpu','ram','storage'):
 for x in json.loads((dest/(cat+'.json')).read_text(encoding='utf-8-sig')):add(cat,'b177',x,[('legacy',x['key'])])
for x in rows:add('cpu','cpu_source',x,[])
for x in profiles:add('cpu','cpu_profile',x,[('model',x['alias'])])
for x in extra:add(x['category'],'opendb',x,[('mpn',v) for v in x.get('mpn',[])])
for x in reference:add(x['category'],'manufacturer',x,[('reference',v) for v in x['aliases']])
for cat,cols in {'cpu':'alias cores threads p_cores e_cores lp_e_cores base_ghz boost_ghz p_base_ghz e_base_ghz p_boost_ghz e_boost_ghz tjmax_c max_operating_c tcase_c tvb_c tdp_w base_power_w turbo_power_w ctdp_up_w ctdp_down_w config_tdp socket memory igpu source source_url','gpu':'chipset memory_gb memory_type memory_bus_bits core_count tdp_w max_gpu_c reference_w core_boost_clock_mhz cooling mpn','ram':'ram_type capacity_gb modules_qty module_capacity_gb speed_mt_s timings voltage_v cas_latency ecc registered profile_support mpn','storage':'storage_type capacity_gb nvme interface form_factor rpm recording tbw operating_min_c operating_max_c mpn'}.items():
 q=','.join("json_extract(data,'$."+s+"') AS "+s for s in cols.split())
 db.execute(f"CREATE VIEW {cat} AS SELECT id,origin,name,{q},data FROM records WHERE category='{cat}'")
db.commit()
print(list(db.execute('select * from counts')))
print(list(db.execute("select category,count(*) from exact_aliases where kind='mpn' group by category")))
print(list(db.execute("select alias,tjmax_c,boost_ghz,turbo_power_w from cpu where origin='cpu_profile' and alias in ('COREI71165G7','COREI714700K','RYZEN77800X3D','COREULTRA7155H')")))
assert db.execute('pragma integrity_check').fetchone()==('ok',)
db.close()
tmp.replace(path)
