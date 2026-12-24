/*
 * The few parts of miniaudio that SRS needs, with plain types only. That way .NET doesn't have to know the layout of
 * miniaudio's structs, which changes between versions.
 */
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

/* one per system: ids must mean the same every time, and other backends of the same system have other ids */
#define MA_ENABLE_ONLY_SPECIFIC_BACKENDS
#if defined(_WIN32)
#define MA_ENABLE_WASAPI
#elif defined(__APPLE__)
#define MA_ENABLE_COREAUDIO
#elif defined(__ANDROID__)
#define MA_ENABLE_AAUDIO
#else
#define MA_ENABLE_PULSEAUDIO
#define MA_ENABLE_ALSA
#endif
#define MA_NO_DECODING
#define MA_NO_ENCODING
#define MA_NO_GENERATION
#define MA_NO_RESOURCE_MANAGER
#define MA_NO_NODE_GRAPH
#define MA_NO_ENGINE
#define MA_API static
#define MINIAUDIO_IMPLEMENTATION
#include "miniaudio.h"

#if defined(_WIN32)
#define SRS_API __declspec(dllexport)
#else
#define SRS_API __attribute__((visibility("default")))
#endif

#define SRS_ID_LENGTH 512

/* sound to fill (32 bit float) for speakers, sound to take (16 bit) for microphones */
typedef void (*srs_audio_data)(void* user, void* sound, ma_uint32 frames);
typedef void (*srs_audio_stopped)(void* user);
typedef void (*srs_audio_found)(void* user, const char* id, const char* name);

typedef struct
{
    ma_device device;
    srs_audio_data data;
    srs_audio_stopped stopped;
    void* user;
} srs_audio_stream;

static void id_to_text(ma_backend backend, const ma_device_id* id, char* text)
{
    size_t i;
    text[0] = 0;
    switch (backend)
    {
#if defined(_WIN32)
    case ma_backend_wasapi: /* the same ids as Windows itself */
        WideCharToMultiByte(CP_UTF8, 0, (const wchar_t*)id->wasapi, -1, text, SRS_ID_LENGTH, NULL, NULL);
        text[SRS_ID_LENGTH - 1] = 0;
        return;
#endif
    case ma_backend_pulseaudio: snprintf(text, SRS_ID_LENGTH, "%s", id->pulse); return;
    case ma_backend_alsa: snprintf(text, SRS_ID_LENGTH, "%s", id->alsa); return;
    case ma_backend_coreaudio: snprintf(text, SRS_ID_LENGTH, "%s", id->coreaudio); return;
    case ma_backend_aaudio: snprintf(text, SRS_ID_LENGTH, "%d", (int)id->aaudio); return;
    default:
        for (i = 0; i < 32; i++) snprintf(text + i * 2, 3, "%02x", ((const unsigned char*)id)[i]);
    }
}

static void on_data(ma_device* device, void* output, const void* input, ma_uint32 frames)
{
    srs_audio_stream* stream = (srs_audio_stream*)device->pUserData;
    stream->data(stream->user, output != NULL ? output : (void*)input, frames);
}

static void on_notification(const ma_device_notification* notification)
{
    srs_audio_stream* stream = (srs_audio_stream*)notification->pDevice->pUserData;
    if (notification->type == ma_device_notification_type_stopped) stream->stopped(stream->user);
}

SRS_API const char* srs_audio_error(int result)
{
    return ma_result_description((ma_result)result);
}

SRS_API int srs_audio_create(ma_context** context)
{
    ma_result result;
    *context = (ma_context*)malloc(sizeof(ma_context));
    if (*context == NULL) return MA_OUT_OF_MEMORY;
    result = ma_context_init(NULL, 0, NULL, *context);
    if (result != MA_SUCCESS)
    {
        free(*context);
        *context = NULL;
    }
    return result;
}

SRS_API void srs_audio_destroy(ma_context* context)
{
    if (context == NULL) return;
    ma_context_uninit(context);
    free(context);
}

static ma_result get_devices(ma_context* context, int microphones, ma_device_info** devices, ma_uint32* count)
{
    ma_device_info* other;
    ma_uint32 others;
    return microphones ? ma_context_get_devices(context, &other, &others, devices, count)
                       : ma_context_get_devices(context, devices, count, &other, &others);
}

/* not from two threads at once */
SRS_API int srs_audio_list(ma_context* context, int microphones, srs_audio_found found, void* user)
{
    ma_device_info* devices;
    ma_uint32 count, i;
    char id[SRS_ID_LENGTH];
    ma_result result = get_devices(context, microphones, &devices, &count);
    if (result != MA_SUCCESS) return result;
    for (i = 0; i < count; i++)
    {
        id_to_text(context->backend, &devices[i].id, id);
        found(user, id, devices[i].name);
    }
    return MA_SUCCESS;
}

/* id: NULL for the default, which miniaudio follows when the player changes it. Not from two threads at once. */
SRS_API int srs_audio_open(ma_context* context, int microphone, const char* id, ma_uint32 rate, ma_uint32 channels,
                           ma_uint32 period, ma_uint32 periods, srs_audio_data data, srs_audio_stopped stopped,
                           void* user, srs_audio_stream** opened)
{
    ma_device_config config = ma_device_config_init(microphone ? ma_device_type_capture : ma_device_type_playback);
    ma_device_id device;
    ma_result result;
    srs_audio_stream* stream;
    *opened = NULL;

    if (id != NULL)
    {
        ma_device_info* devices;
        ma_uint32 count, i;
        char text[SRS_ID_LENGTH];
        result = get_devices(context, microphone, &devices, &count);
        if (result != MA_SUCCESS) return result;
        for (i = 0; i < count; i++)
        {
            id_to_text(context->backend, &devices[i].id, text);
            if (strcmp(text, id) == 0) break;
        }
        if (i == count) return MA_NO_DEVICE;
        device = devices[i].id;
    }

    config.sampleRate = rate;
    config.periodSizeInFrames = period;
    config.periods = periods;
    config.performanceProfile = ma_performance_profile_low_latency;
    config.noPreSilencedOutputBuffer = MA_TRUE;
    config.noFixedSizedCallback = MA_TRUE; /* it would need another buffer, which is more delay */
    config.dataCallback = on_data;
    config.notificationCallback = on_notification;
    if (microphone)
    {
        config.capture.pDeviceID = id != NULL ? &device : NULL;
        config.capture.format = ma_format_s16;
        config.capture.channels = channels;
    }
    else
    {
        config.playback.pDeviceID = id != NULL ? &device : NULL;
        config.playback.format = ma_format_f32;
        config.playback.channels = channels;
        /* stereo stays on the two front speakers of a surround system */
        config.playback.channelMixMode = ma_channel_mix_mode_simple;
    }

    stream = (srs_audio_stream*)malloc(sizeof(srs_audio_stream));
    if (stream == NULL) return MA_OUT_OF_MEMORY;
    stream->data = data;
    stream->stopped = stopped;
    stream->user = user;
    config.pUserData = stream;
    result = ma_device_init(context, &config, &stream->device);
    if (result != MA_SUCCESS)
    {
        free(stream);
        return result;
    }
    *opened = stream;
    return MA_SUCCESS;
}

SRS_API int srs_audio_start(srs_audio_stream* stream)
{
    return ma_device_start(&stream->device);
}

/* waits for the callbacks, so never call it from one */
SRS_API void srs_audio_close(srs_audio_stream* stream)
{
    if (stream == NULL) return;
    ma_device_uninit(&stream->device);
    free(stream);
}
