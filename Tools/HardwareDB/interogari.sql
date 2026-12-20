SELECT * FROM counts;
SELECT name,tjmax_c,max_operating_c,tdp_w,base_power_w,turbo_power_w,boost_ghz,source_url
FROM cpu WHERE origin='cpu_profile' AND alias IN ('COREI714700K','RYZEN77800X3D','COREULTRA7155H');
SELECT name,reference_w,max_gpu_c FROM gpu WHERE origin='manufacturer';
SELECT name,capacity_gb,tbw,rpm,recording,operating_max_c FROM storage WHERE origin='manufacturer';
SELECT r.name,r.speed_mt_s,r.timings,r.voltage_v FROM ram r JOIN exact_aliases a ON r.id=a.record_id
WHERE a.category='ram' AND a.kind='mpn' AND a.alias='CTCED548G6400HC32ADC01';
