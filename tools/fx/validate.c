/* Checks PocketHedron's .fxb effects with MojoShader, the library FNA uses to read them.
 * For each effect: parses it as FNA would, lists its parameters, and translates its shader to the given
 * profile (spirv for Vulkan on the phone, glsl or glsles for OpenGL), printing any error.
 * Build: cc tools/fx/validate.c -I/usr/include/mojoshader -lmojoshader -o /tmp/fxcheck
 * Run:   /tmp/fxcheck spirv port/FezShims/Fx/*.fxb                                          */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "mojoshader.h"
#include "mojoshader_effects.h"

static const char *profile; static const char *lastError = "";
static FILE *dump;
static void *compile(const char *mainfn, const unsigned char *buf, const unsigned int len,
                     const MOJOSHADER_swizzle *sw, const unsigned int swc, const MOJOSHADER_samplerMap *sm, const unsigned int smc)
{
    const MOJOSHADER_parseData *pd = MOJOSHADER_parse(profile, mainfn, buf, len, sw, swc, sm, smc, NULL, NULL, NULL);
    if (pd->error_count) { lastError = pd->errors[0].error; return (void *) pd; }
    if (dump) fwrite(pd->output, 1, pd->output_len, dump);
    return (void *) pd;
}
static void addref(void *s) {}
static void del(void *s) { MOJOSHADER_freeParseData((const MOJOSHADER_parseData *) s); }
static MOJOSHADER_parseData *data(void *s) { return (MOJOSHADER_parseData *) s; }
static void bind(void *v, void *p) {}
static void bound(void **v, void **p) { *v = *p = NULL; }
static void map(float **a, int **b, unsigned char **c, float **d, int **e, unsigned char **f) {}
static void unmap(void) {}
static const char *err(void) { return lastError; }

int main(int argc, char **argv)
{
    int bad = 0;
    profile = argv[1];
    for (int i = 2; i < argc; i++)
    {
        FILE *fp = fopen(argv[i], "rb"); fseek(fp, 0, SEEK_END); long n = ftell(fp); rewind(fp);
        unsigned char *buf = malloc(n); fread(buf, 1, n, fp); fclose(fp);
        char out[512]; snprintf(out, sizeof out, "%s.%s", argv[i], profile); dump = fopen(out, "wb");
        MOJOSHADER_effectShaderContext ctx = { compile, addref, del, data, bind, bound, map, unmap, err, NULL, NULL, NULL };
        MOJOSHADER_effect *e = MOJOSHADER_compileEffect(buf, n, NULL, 0, NULL, 0, &ctx);
        fclose(dump);
        printf("%s: %d errors, %d params, %d techniques", argv[i], e->error_count, e->param_count, e->technique_count);
        for (int k = 0; k < e->param_count; k++) printf(" %s", e->params[k].value.name);
        printf("\n");
        for (int k = 0; k < e->error_count; k++) { printf("  error: %s\n", e->errors[k].error); bad = 1; }
        if (e->technique_count != 1) bad = 1;
        free(buf);
    }
    return bad;
}
