#include "wakedog_ort.h"

#include <pthread.h>
#include <stdlib.h>
#include <string.h>

#include <onnxruntime/onnxruntime_c_api.h>

struct WDSession {
    OrtSession *session;
    OrtMemoryInfo *memory;
    char *input_name;
    char *output_name;
    WDInputInfo info;
};

static const OrtApi *ort;
static OrtEnv *env;
static char *env_error;
static pthread_once_t env_once = PTHREAD_ONCE_INIT;

/// Turns a failed status into a message and releases it. NULL means success.
static char *take(OrtStatus *status) {
    if (!status) return NULL;
    char *message = strdup(ort->GetErrorMessage(status));
    ort->ReleaseStatus(status);
    return message ? message : strdup("out of memory");
}

#define TRY(call)                          \
    do {                                   \
        if ((error = take(call))) goto done; \
    } while (0)

static void create_env(void) {
    ort = OrtGetApiBase()->GetApi(ORT_API_VERSION);
    if (!ort) {
        env_error = "The ONNX Runtime library does not match its headers";
        return;
    }
    env_error = take(ort->CreateEnv(ORT_LOGGING_LEVEL_ERROR, "wakedog", &env));
}

static char *read_input_info(WDSession *s) {
    OrtTypeInfo *type = NULL;
    const OrtTensorTypeAndShapeInfo *tensor = NULL;
    char *error = NULL;
    TRY(ort->SessionGetInputCount(s->session, &s->info.input_count));
    if (s->info.input_count == 0) goto done;
    TRY(ort->SessionGetInputTypeInfo(s->session, 0, &type));
    TRY(ort->CastTypeInfoToTensorInfo(type, &tensor));
    if (!tensor) goto done;
    ONNXTensorElementDataType element;
    TRY(ort->GetTensorElementType(tensor, &element));
    size_t rank;
    TRY(ort->GetDimensionsCount(tensor, &rank));
    if (rank > WD_MAX_RANK) goto done;
    TRY(ort->GetDimensions(tensor, s->info.dims, rank));
    s->info.rank = rank;
    s->info.is_float_tensor = element == ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT;
done:
    if (type) ort->ReleaseTypeInfo(type);
    return error;
}

static char *copy_name(WDSession *s, bool input, char **out) {
    OrtAllocator *allocator;
    char *name = NULL;
    char *error = NULL;
    TRY(ort->GetAllocatorWithDefaultOptions(&allocator));
    TRY(input ? ort->SessionGetInputName(s->session, 0, allocator, &name)
              : ort->SessionGetOutputName(s->session, 0, allocator, &name));
    *out = strdup(name);
    TRY(ort->AllocatorFree(allocator, name));
done:
    return error;
}

char *wd_session_open(const char *path, WDSession **out) {
    *out = NULL;
    pthread_once(&env_once, create_env);
    if (env_error) return strdup(env_error);

    OrtSessionOptions *options = NULL;
    char *error = NULL;
    size_t outputs = 0;
    WDSession *s = calloc(1, sizeof *s);
    if (!s) return strdup("out of memory");
    TRY(ort->CreateSessionOptions(&options));
    // The models are small, so one thread is fast enough and saves energy.
    TRY(ort->SetIntraOpNumThreads(options, 1));
    TRY(ort->SetInterOpNumThreads(options, 1));
    TRY(ort->CreateSession(env, path, options, &s->session));
    TRY(ort->CreateCpuMemoryInfo(OrtArenaAllocator, OrtMemTypeDefault, &s->memory));
    error = read_input_info(s);
    if (error) goto done;
    TRY(ort->SessionGetOutputCount(s->session, &outputs));
    if (s->info.input_count == 0 || outputs == 0) {
        error = strdup("The model has no input or no output");
        goto done;
    }
    error = copy_name(s, true, &s->input_name);
    if (!error) error = copy_name(s, false, &s->output_name);
done:
    if (options) ort->ReleaseSessionOptions(options);
    if (error) wd_session_close(s);
    else *out = s;
    return error;
}

void wd_session_close(WDSession *s) {
    if (!s) return;
    if (s->session) ort->ReleaseSession(s->session);
    if (s->memory) ort->ReleaseMemoryInfo(s->memory);
    free(s->input_name);
    free(s->output_name);
    free(s);
}

WDInputInfo wd_session_input_info(const WDSession *s) { return s->info; }

char *wd_session_run(WDSession *s, const float *input, size_t input_count, const int64_t *shape, size_t rank,
                     float *output, size_t capacity, size_t *written) {
    *written = 0;
    OrtValue *in = NULL;
    OrtValue *result = NULL;
    OrtTensorTypeAndShapeInfo *info = NULL;
    char *error = NULL;
    int is_tensor = 0;
    ONNXTensorElementDataType element;
    size_t count = 0;
    float *data = NULL;
    const char *input_names[] = {s->input_name};
    const char *output_names[] = {s->output_name};

    // ONNX Runtime only reads from this buffer, although its signature is not const.
    TRY(ort->CreateTensorWithDataAsOrtValue(s->memory, (void *)input, input_count * sizeof(float), shape, rank,
                                            ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT, &in));
    TRY(ort->Run(s->session, NULL, input_names, (const OrtValue *const *)&in, 1, output_names, 1, &result));
    TRY(ort->IsTensor(result, &is_tensor));
    if (!is_tensor) {
        error = strdup("Expected a tensor output");
        goto done;
    }
    TRY(ort->GetTensorTypeAndShape(result, &info));
    TRY(ort->GetTensorElementType(info, &element));
    TRY(ort->GetTensorShapeElementCount(info, &count));
    if (element != ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT || count > capacity) {
        error = strdup("The output is not a float tensor of the expected size");
        goto done;
    }
    TRY(ort->GetTensorMutableData(result, (void **)&data));
    memcpy(output, data, count * sizeof(float));
    *written = count;
done:
    if (info) ort->ReleaseTensorTypeAndShapeInfo(info);
    if (result) ort->ReleaseValue(result);
    if (in) ort->ReleaseValue(in);
    return error;
}
