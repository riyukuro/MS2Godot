/**************************************************************************/
/*  pt_denoiser_api.h                                                     */
/**************************************************************************/
/* Plain C interface between the engine and an optional path tracing      */
/* denoiser plugin. The plugin is a shared library the user builds and    */
/* places in a "denoiser" folder next to the executable; the engine runs  */
/* unchanged when it is absent. Vulkan handles cross as integers/pointers */
/* so neither side needs the other's headers.                             */
/**************************************************************************/

#ifndef PT_DENOISER_API_H
#define PT_DENOISER_API_H

#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define PT_DENOISER_API_VERSION 1u
#define PT_DENOISER_ENTRY_POINT "pt_denoiser_get_api"

#if defined(_WIN32)
#define PT_DENOISER_EXPORT __declspec(dllexport)
#else
#define PT_DENOISER_EXPORT __attribute__((visibility("default")))
#endif

/* Capability bits returned by init(). Zero means the plugin cannot run. */
#define PT_DENOISER_CAP_RAY_RECONSTRUCTION 0x1u /* denoise at the render size */
#define PT_DENOISER_CAP_UPSCALE 0x2u /* denoise while upscaling to a larger output */

/* Device features the plugin needs enabled at device creation. */
#define PT_DENOISER_FEATURE_BUFFER_DEVICE_ADDRESS 0x1u

/* PtDenoiserFrame.flags */
#define PT_DENOISER_FRAME_RESET 0x1u /* drop history: camera cut, new field, size or mode change */
#define PT_DENOISER_FRAME_DEPTH_INVERTED 0x2u /* depth is reverse-Z (1 = near) */

typedef void (*PtDenoiserVoidFunction)(void);
/* vkGetInstanceProcAddr / vkGetDeviceProcAddr with the handles as pointers. */
typedef PtDenoiserVoidFunction (*PtDenoiserGetInstanceProcAddr)(void *instance, const char *name);
typedef PtDenoiserVoidFunction (*PtDenoiserGetDeviceProcAddr)(void *device, const char *name);

typedef struct PtDenoiserDeviceInfo {
	uint32_t struct_size;
	uint32_t vulkan_api_version; /* instance API version */
	void *instance; /* VkInstance */
	void *physical_device; /* VkPhysicalDevice */
	void *device; /* VkDevice */
	PtDenoiserGetInstanceProcAddr get_instance_proc_addr;
	PtDenoiserGetDeviceProcAddr get_device_proc_addr;
	uint32_t features; /* PT_DENOISER_FEATURE_* enabled on the device */
	uint32_t reserved;
	const char *data_dir; /* writable per-user folder, UTF-8, exists */
	const char *plugin_dir; /* folder holding the plugin, UTF-8 */
} PtDenoiserDeviceInfo;

typedef struct PtDenoiserImage {
	uint64_t image; /* VkImage, 0 when not provided */
	uint64_t view; /* VkImageView of the whole image */
	uint32_t format; /* VkFormat */
	uint32_t width;
	uint32_t height;
} PtDenoiserImage;

/* One evaluation, recorded into command_buffer. Inputs are in
 * VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL and the output in
 * VK_IMAGE_LAYOUT_GENERAL; the engine places the barriers around the call.
 * The plugin must leave the layouts as it found them. */
typedef struct PtDenoiserFrame {
	uint32_t struct_size;
	uint32_t flags; /* PT_DENOISER_FRAME_* */
	uint64_t view_key; /* stable per viewport/view: one history per key */
	void *command_buffer; /* VkCommandBuffer, recording */

	PtDenoiserImage color; /* noisy linear HDR radiance, render size */
	PtDenoiserImage output; /* linear HDR result, output size, storage */
	PtDenoiserImage depth; /* NDC depth, R32F, render size */
	PtDenoiserImage motion; /* previous minus current position, UV units */
	PtDenoiserImage diffuse_albedo;
	PtDenoiserImage specular_albedo;
	PtDenoiserImage normal_roughness; /* world-space normal xyz, roughness w */
	PtDenoiserImage specular_motion; /* optional, image 0 when absent */

	uint32_t render_width;
	uint32_t render_height;
	uint32_t output_width;
	uint32_t output_height;

	float jitter_x; /* sub-pixel camera jitter in render pixels */
	float jitter_y;
	float motion_scale_x; /* multiply motion by this to get pixels */
	float motion_scale_y;

	float world_to_view[16]; /* column-major, camera looks down -Z */
	float view_to_clip[16]; /* column-major engine projection (OpenGL-style clip, z -1..1), without jitter;
	                         * depth holds reverse-Z Vulkan NDC (1 near, 0 far), not this matrix's z */

	float frame_time_ms;
	uint32_t reserved;
} PtDenoiserFrame;

typedef struct PtDenoiserApi {
	uint32_t struct_size;
	uint32_t api_version; /* PT_DENOISER_API_VERSION the plugin was built against */
	const char *name;

	/* Instance extensions to enable; the engine enables those the loader has. */
	uint32_t (*instance_extensions)(const char *const **r_names);
	/* Device extensions to enable for this physical device. */
	uint32_t (*device_extensions)(void *instance, void *physical_device, PtDenoiserGetInstanceProcAddr get_instance_proc_addr, const char *const **r_names);
	uint32_t required_features; /* PT_DENOISER_FEATURE_* */

	/* Called once after the device exists. Returns PT_DENOISER_CAP_* bits,
	 * 0 when the plugin cannot run (r_message says why). */
	uint32_t (*init)(const PtDenoiserDeviceInfo *info, const char **r_message);
	/* Records one evaluation. Returns 0 on success. */
	int32_t (*evaluate)(const PtDenoiserFrame *frame);
	/* The view's buffers are gone; free its history. Called once no frame in
	 * flight can still use it. */
	void (*release_view)(uint64_t view_key);
	/* Called before the device is destroyed. */
	void (*shutdown)(void);
} PtDenoiserApi;

typedef const PtDenoiserApi *(*PtDenoiserGetApi)(uint32_t engine_api_version);

#ifdef __cplusplus
}
#endif

#endif // PT_DENOISER_API_H
