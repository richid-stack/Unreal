import sys
f = sys.argv[1] + '/src/gallium/frontends/lavapipe/lvp_pipeline.c'
t = open(f).read()
old = """       pipeline->layout = lvp_pipeline_layout_from_handle(pCreateInfo->layout);
       vk_pipeline_layout_ref(&pipeline->layout->vk);
    }
    pipeline->force_min_sample = false;

    pipeline->type = LVP_PIPELINE_COMPUTE;"""
new = """       pipeline->layout = lvp_pipeline_layout_from_handle(pCreateInfo->layout);
       fprintf(stderr, "LVPDBG compute flags=0x%llx layout=%p refcnt=%d pnext=%p\\n", (unsigned long long)flags, (void*)pipeline->layout, pipeline->layout ? (int)pipeline->layout->vk.ref_cnt : -1, (const void*)pCreateInfo->pNext);
       if (pipeline->layout && pipeline->layout->vk.ref_cnt >= 1)
          vk_pipeline_layout_ref(&pipeline->layout->vk);
       else
          pipeline->layout = NULL;
    }
    pipeline->force_min_sample = false;

    pipeline->type = LVP_PIPELINE_COMPUTE;"""
assert old in t, "anchor not found"
open(f, 'w').write(t.replace(old, new))
print("patched compute init")
