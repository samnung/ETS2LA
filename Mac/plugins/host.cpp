// A stand-in for the game: loads one SCS SDK plugin and initialises it the
// way the game would, so plugins can be checked without starting the game.
// Built as x86_64, like the game, so it runs under Rosetta.
//
// Usage: host <telemetry|input> <dylib> [--poll]
//
// Prints "init=<result>" (0 is SCS_RESULT_ok), then waits until stdin closes
// or it receives SIGTERM, and shuts the plugin down. With "input ... --poll" it also asks the plugin's
// input device for its events every 100 ms, like the game does once per frame,
// and prints "event <input index> <value>" whenever a value changes.
#include <dlfcn.h>
#include <poll.h>
#include <signal.h>
#include <unistd.h>

#include <cstdio>
#include <cstring>
#include <vector>

#include "scssdk_telemetry.h"
#include "scssdk_input.h"
#include "eurotrucks2/scssdk_eut2.h"
#include "eurotrucks2/scssdk_telemetry_eut2.h"
#include "eurotrucks2/scssdk_input_eut2.h"

static scs_input_device_t registered_device;
static bool has_device = false;
static volatile sig_atomic_t stop_requested = 0;

static void request_stop(int)
{
    stop_requested = 1;
}

static SCSAPI_VOID log_stub(const scs_log_type_t type, const scs_string_t message)
{
    fprintf(stderr, "plugin log (%d): %s\n", (int)type, message);
}

static SCSAPI_RESULT register_for_event_stub(const scs_event_t, const scs_telemetry_event_callback_t, const scs_context_t)
{
    return SCS_RESULT_ok;
}

static SCSAPI_RESULT unregister_from_event_stub(const scs_event_t)
{
    return SCS_RESULT_ok;
}

static SCSAPI_RESULT register_for_channel_stub(const scs_string_t, const scs_u32_t, const scs_value_type_t, const scs_u32_t, const scs_telemetry_channel_callback_t, const scs_context_t)
{
    return SCS_RESULT_ok;
}

static SCSAPI_RESULT unregister_from_channel_stub(const scs_string_t, const scs_u32_t, const scs_value_type_t)
{
    return SCS_RESULT_ok;
}

static SCSAPI_RESULT register_device_stub(const scs_input_device_t *const device_info)
{
    registered_device = *device_info;
    has_device = true;
    return SCS_RESULT_ok;
}

static void fill_common(scs_sdk_init_params_v100_t &common, const scs_u32_t game_version)
{
    common.game_name = "Euro Truck Simulator 2";
    common.game_id = SCS_GAME_ID_EUT2;
    common.game_version = game_version;
    common.log = log_stub;
}

// Returns false once stdin is closed.
static bool wait_for_stdin(const int milliseconds)
{
    struct pollfd in = { STDIN_FILENO, POLLIN, 0 };
    if (poll(&in, 1, milliseconds) > 0) {
        char buffer[64];
        if (read(STDIN_FILENO, buffer, sizeof(buffer)) <= 0) {
            return false;
        }
    }
    return true;
}

// Drains the device's events for one "frame" and prints the values that changed.
static void poll_device(std::vector<float> &last_values)
{
    if (!has_device || registered_device.input_event_callback == nullptr) {
        return;
    }

    if (last_values.size() != registered_device.input_count) {
        last_values.assign(registered_device.input_count, 0.0f);
    }

    scs_u32_t flags = SCS_INPUT_EVENT_CALLBACK_FLAG_first_in_frame;
    for (scs_u32_t guard = 0; guard <= registered_device.input_count; guard++) {
        scs_input_event_t event;
        memset(&event, 0, sizeof(event));
        if (registered_device.input_event_callback(&event, flags, registered_device.callback_context) != SCS_RESULT_ok) {
            break;
        }
        flags = 0;

        if (event.input_index >= registered_device.input_count) {
            continue;
        }

        const bool is_float = registered_device.inputs[event.input_index].value_type == SCS_VALUE_TYPE_float;
        const float value = is_float ? event.value_float.value : (event.value_bool.value ? 1.0f : 0.0f);
        if (value == last_values[event.input_index]) {
            continue;
        }

        last_values[event.input_index] = value;
        if (is_float) {
            printf("event %u %f\n", event.input_index, value);
        } else {
            printf("event %u %d\n", event.input_index, value != 0.0f ? 1 : 0);
        }
    }
}

int main(int argc, char **argv)
{
    if (argc < 3) {
        fprintf(stderr, "usage: host <telemetry|input> <dylib> [--poll]\n");
        return 2;
    }

    const bool is_telemetry = strcmp(argv[1], "telemetry") == 0;
    const bool should_poll = argc > 3 && strcmp(argv[3], "--poll") == 0;
    setvbuf(stdout, nullptr, _IOLBF, 0);

    void *library = dlopen(argv[2], RTLD_NOW);
    if (library == nullptr) {
        printf("dlopen failed: %s\n", dlerror());
        return 1;
    }

    scs_result_t result;
    if (is_telemetry) {
        typedef scs_result_t (*init_t)(const scs_u32_t, const scs_telemetry_init_params_t *const);
        init_t init = (init_t)dlsym(library, "scs_telemetry_init");
        if (init == nullptr) {
            printf("scs_telemetry_init not found\n");
            return 1;
        }

        scs_telemetry_init_params_v101_t params;
        memset(&params, 0, sizeof(params));
        fill_common(params.common, SCS_TELEMETRY_EUT2_GAME_VERSION_CURRENT);
        params.register_for_event = register_for_event_stub;
        params.unregister_from_event = unregister_from_event_stub;
        params.register_for_channel = register_for_channel_stub;
        params.unregister_from_channel = unregister_from_channel_stub;
        result = init(SCS_TELEMETRY_VERSION_1_01, &params);
    } else {
        typedef scs_result_t (*init_t)(const scs_u32_t, const scs_input_init_params_t *const);
        init_t init = (init_t)dlsym(library, "scs_input_init");
        if (init == nullptr) {
            printf("scs_input_init not found\n");
            return 1;
        }

        scs_input_init_params_v100_t params;
        memset(&params, 0, sizeof(params));
        fill_common(params.common, SCS_INPUT_EUT2_GAME_VERSION_CURRENT);
        params.register_device = register_device_stub;
        result = init(SCS_INPUT_VERSION_1_00, &params);
    }

    printf("init=%d\n", (int)result);
    if (result != SCS_RESULT_ok) {
        return 1;
    }

    signal(SIGTERM, request_stop);
    signal(SIGINT, request_stop);

    std::vector<float> last_values;
    while (!stop_requested && wait_for_stdin(100)) {
        if (should_poll) {
            poll_device(last_values);
        }
    }

    typedef void (*shutdown_t)(void);
    shutdown_t shutdown = (shutdown_t)dlsym(library, is_telemetry ? "scs_telemetry_shutdown" : "scs_input_shutdown");
    if (shutdown != nullptr) {
        shutdown();
    }
    return 0;
}
