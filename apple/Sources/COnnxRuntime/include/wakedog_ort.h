// The small part of ONNX Runtime that WakeDog needs, as plain C functions that Swift can call.
#ifndef WAKEDOG_ORT_H
#define WAKEDOG_ORT_H

#include <stdbool.h>
#include <stddef.h>
#include <stdint.h>

#define WD_MAX_RANK 8

typedef struct WDSession WDSession;

typedef struct {
    size_t input_count;
    /// The fields below describe the first input.
    bool is_float_tensor;
    size_t rank;
    /// -1 stands for a size that is not fixed.
    int64_t dims[WD_MAX_RANK];
} WDInputInfo;

/// Functions that can fail return NULL on success, or a message that the caller frees with free().

char *_Nullable wd_session_open(const char *_Nonnull path, WDSession *_Nullable *_Nonnull out);
void wd_session_close(WDSession *_Nullable session);
WDInputInfo wd_session_input_info(const WDSession *_Nonnull session);

/// Runs the model with one float input and copies its first output to `output`.
/// Fails when the output is not a float tensor or has more than `capacity` values.
char *_Nullable wd_session_run(WDSession *_Nonnull session,
                               const float *_Nonnull input, size_t input_count,
                               const int64_t *_Nonnull shape, size_t rank,
                               float *_Nonnull output, size_t capacity, size_t *_Nonnull written);

#endif
