import sys, re
f = sys.argv[1] + '/src/gallium/frontends/lavapipe/lvp_pipeline.c'
t = open(f).read()
pat = re.compile(r'(\n[ ]*)pipeline->layout = lvp_pipeline_layout_from_handle\(pCreateInfo->layout\);\n[ ]*vk_pipeline_layout_ref\(&pipeline->layout->vk\);\n(?=[ ]*\}\n[ ]*pipeline->force_min_sample)')
def rep(m):
    ind = m.group(1)
    return (ind + 'pipeline->layout = lvp_pipeline_layout_from_handle(pCreateInfo->layout);' +
            ind + 'fprintf(stderr, "LVPDBG compute flags=0x%llx layout=%p refcnt=%d\\n", (unsigned long long)flags, (void*)pipeline->layout, pipeline->layout ? (int)pipeline->layout->vk.ref_cnt : -1);' +
            ind + 'if (pipeline->layout && pipeline->layout->vk.ref_cnt >= 1) vk_pipeline_layout_ref(&pipeline->layout->vk); else pipeline->layout = NULL;\n')
t2, n = pat.subn(rep, t)
assert n == 1, "anchor matches: %d" % n
open(f, 'w').write(t2)
print("patched compute init")
