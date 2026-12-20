import json
from pathlib import Path
out=[]
def ref(category,source,name,aliases,**kw):
 out.append(dict(category=category,source_url=source,name=name,aliases=aliases,**kw))
nvidia='https://www.nvidia.com/en-gb/geforce/graphics-cards/compare/'
for models,temps,powers in [('5090 5080 5070Ti 5070 5060Ti 5060 5050',[90,88,88,85,87,89,87],[575,360,300,250,180,145,130]),('4090 4080SUPER 4080 4070TiSUPER 4070Ti 4070SUPER 4070 4060Ti 4060',[90]*9,[450,320,320,285,285,220,200,[160,165],115]),('3090Ti 3090 3080Ti 3080 3070Ti 3070 3060Ti 3060 3050-8GB 3050-6GB',[92]+[93]*9,[450,350,350,[320,350],290,220,200,170,130,70]),('2080Ti 2080SUPER 2080 2070SUPER 2070 2060SUPER 2060',[89,89,88,88,89,89,88],[260,250,225,215,185,175,[160,185]])]:
 for sku,t,w in zip(models.split(),temps,powers,strict=True):
  model='RTX '+sku.replace('Ti',' Ti').replace('SUPER',' SUPER')
  ref('gpu',nvidia,'GeForce '+model,[model,'GeForce '+model,'NVIDIA GeForce '+model],max_gpu_c=t,**{('reference_w' if isinstance(w,int) else 'reference_options_w'):w},platform='desktop_reference')
for model,rpm in zip('ST24000DM001 ST20000DM001 ST16000DM001 ST8000DM004 ST6000DM003 ST4000DM004 ST3000DM007 ST2000DM005 ST2000DM008 ST1000DM014'.split(),[7200]*3+[5400]*5+[7200]*2):
 cmr=model[:4] in ['ST24','ST20','ST16'] and len(model)==12
 ref('storage','https://www.seagate.com/content/dam/seagate/en_au/content-fragments/products/datasheets/barracuda-3-5-hdd/barracuda-3-5-hdd-DS17-1-2501US-en_AU.pdf','Seagate BarraCuda '+model,[model,'Seagate '+model],storage_type='HDD',rpm=rpm,capacity_gb=int(model[2:-5]),recording='CMR' if cmr else 'SMR',operating_min_c=10 if cmr else 0,operating_max_c=60)
for gb,tbw in [(240,80),(480,160),(960,300)]:
 model='SA400S37/'+str(gb)+'G'
 ref('storage','https://www.kingston.com/datasheets/sa400_EN.pdf','Kingston A400 '+str(gb)+'GB',[model,'KINGSTON '+model],storage_type='SSD',nvme=False,capacity_gb=gb,tbw=tbw,operating_min_c=0,operating_max_c=70)
for tb in [1,2,4]:
 model='MZ-V9P'+str(tb)+'T0'
 ref('storage','https://download.semiconductor.samsung.com/resources/brochure/990_PRO_Series_Brouchure_Web_Version_1.0_230509.pdf','Samsung SSD 990 PRO '+str(tb)+'TB',[model+'BW',model+'CW','Samsung SSD 990 PRO '+str(tb)+'TB'],storage_type='SSD',nvme=True,capacity_gb=tb*1000,tbw=tb*600)
(Path(__file__).parent/'Surse/manufacturer.json').write_text(json.dumps(out,indent=2),encoding='utf-8')
