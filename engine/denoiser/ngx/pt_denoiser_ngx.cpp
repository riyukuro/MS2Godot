// NVIDIA DLSS Ray Reconstruction as the optional path tracing denoiser (engine/denoiser/pt_denoiser_api.h).
//
// Our code, calling NGX directly. It is compiled only by the user, against the NVIDIA DLSS SDK they downloaded under
// their own licence agreement with NVIDIA (engine/denoiser/build.sh --ngx-sdk <path>); no SDK file is part of this
// repository. See docs/dlss-ray-reconstruction.md.
//
// This directory has an additional permission under GNU AGPL version 3 section 7 for linking with the NVIDIA SDK:
// engine/denoiser/ngx/LICENSE-EXCEPTION.txt.
//
// The engine hands over the noisy linear radiance and the guide buffers at the render size; the plugin records one
// DLSS-RR evaluation into the engine's command buffer, writing linear HDR at the output size (equal for DLAA, larger
// when upscaling). One NGX feature per engine view; it is recreated when the sizes or the depth direction change, and
// a replaced feature is released after enough later evaluations that no frame in flight can still use it, or with its
// view.

#include "../pt_denoiser_api.h"

#include <cstddef>
#include <vulkan/vulkan.h>

#include <nvsdk_ngx_helpers_vk.h>
#include <nvsdk_ngx_helpers_dlssd_vk.h>

#include <cstdarg>
#include <cstdio>
#include <cstring>
#include <mutex>
#include <string>
#include <vector>

namespace {

// Identifies this integration to NGX (NVSDK_NGX_ENGINE_TYPE_CUSTOM takes any GUID-shaped project id).
const char *const PROJECT_ID = "8478b509-6fcc-4d80-bef9-d8f7c5267b6b";
const char *const ENGINE_VERSION = "1";
// A replaced feature may still be referenced by command buffers in flight; release it after this many evaluations.
const uint64_t RETIRE_AFTER_EVALUATIONS = 16;

struct Feature {
	uint64_t view_key = 0;
	NVSDK_NGX_Handle *handle = nullptr;
	uint32_t render_width = 0, render_height = 0, output_width = 0, output_height = 0;
	int create_flags = 0;
	// The last create that failed: not tried again for the same sizes and flags until a reset.
	bool create_failed = false;
	uint32_t failed_render_width = 0, failed_render_height = 0, failed_output_width = 0, failed_output_height = 0;
	int failed_create_flags = 0;
};

struct Retired {
	uint64_t view_key;
	NVSDK_NGX_Handle *handle;
	uint64_t release_at;
};

struct State {
	std::mutex mutex;
	FILE *log = nullptr;
	bool initialized = false;
	VkDevice device = VK_NULL_HANDLE;
	NVSDK_NGX_Parameter *parameters = nullptr;
	std::vector<Feature> features;
	std::vector<Retired> retired;
	uint64_t evaluations = 0;
	uint32_t failures_logged = 0;
	std::wstring app_data_dir;
	std::vector<std::wstring> search_dirs;
	std::vector<const wchar_t *> search_dir_list;
	std::vector<std::string> instance_extensions, device_extensions;
	std::vector<const char *> instance_extension_list, device_extension_list;
	std::string message;
};

State &state() {
	static State s;
	return s;
}

void log_line(const char *p_format, ...) {
	State &s = state();
	if (!s.log) {
		return;
	}
	va_list args;
	va_start(args, p_format);
	vfprintf(s.log, p_format, args);
	va_end(args);
	fputc('\n', s.log);
	fflush(s.log);
}

void NVSDK_CONV ngx_log(const char *p_message, NVSDK_NGX_Logging_Level, NVSDK_NGX_Feature) {
	static std::mutex log_mutex;
	std::lock_guard<std::mutex> lock(log_mutex);
	State &s = state();
	if (s.log && p_message) {
		fputs(p_message, s.log);
		size_t len = strlen(p_message);
		if (len == 0 || p_message[len - 1] != '\n') {
			fputc('\n', s.log);
		}
		fflush(s.log);
	}
}

// UTF-8 to wchar_t (UTF-32 on Linux, UTF-16 on Windows); NGX takes its paths as wide strings.
std::wstring widen(const char *p_utf8) {
	std::wstring out;
	const unsigned char *c = reinterpret_cast<const unsigned char *>(p_utf8 ? p_utf8 : "");
	while (*c) {
		uint32_t cp = *c;
		int extra = 0;
		if (cp >= 0xF0) {
			cp &= 0x07;
			extra = 3;
		} else if (cp >= 0xE0) {
			cp &= 0x0F;
			extra = 2;
		} else if (cp >= 0xC0) {
			cp &= 0x1F;
			extra = 1;
		}
		c++;
		for (int i = 0; i < extra && (*c & 0xC0) == 0x80; i++, c++) {
			cp = (cp << 6) | (*c & 0x3F);
		}
		if (sizeof(wchar_t) == 2 && cp >= 0x10000) {
			cp -= 0x10000;
			out.push_back(wchar_t(0xD800 + (cp >> 10)));
			out.push_back(wchar_t(0xDC00 + (cp & 0x3FF)));
		} else {
			out.push_back(wchar_t(cp));
		}
	}
	return out;
}

void add_unique(std::vector<std::string> &r_list, const char *p_name) {
	for (const std::string &name : r_list) {
		if (name == p_name) {
			return;
		}
	}
	r_list.emplace_back(p_name);
}

const char *const *as_list(const std::vector<std::string> &p_names, std::vector<const char *> &r_list) {
	r_list.clear();
	for (const std::string &name : p_names) {
		r_list.push_back(name.c_str());
	}
	return r_list.data();
}

NVSDK_NGX_Resource_VK image_resource(const PtDenoiserImage &p_image, bool p_write) {
	VkImageSubresourceRange range = {};
	range.aspectMask = VK_IMAGE_ASPECT_COLOR_BIT;
	range.levelCount = 1;
	range.layerCount = 1;
	return NVSDK_NGX_Create_ImageView_Resource_VK(reinterpret_cast<VkImageView>(p_image.view), reinterpret_cast<VkImage>(p_image.image),
			range, VkFormat(p_image.format), p_image.width, p_image.height, p_write);
}

// DLSS-RR picks its model and quality from the scale; DLAA when the output is the render size.
NVSDK_NGX_PerfQuality_Value quality_for(const PtDenoiserFrame &p_frame) {
	const float ratio = float(p_frame.output_width) / float(p_frame.render_width ? p_frame.render_width : 1);
	if (ratio <= 1.01f) {
		return NVSDK_NGX_PerfQuality_Value_DLAA;
	} else if (ratio < 1.55f) {
		return NVSDK_NGX_PerfQuality_Value_MaxQuality;
	} else if (ratio < 1.8f) {
		return NVSDK_NGX_PerfQuality_Value_Balanced;
	} else if (ratio < 2.5f) {
		return NVSDK_NGX_PerfQuality_Value_MaxPerf;
	}
	return NVSDK_NGX_PerfQuality_Value_UltraPerformance;
}

void release_retired(bool p_all) {
	State &s = state();
	for (size_t i = 0; i < s.retired.size();) {
		if (p_all || s.evaluations >= s.retired[i].release_at) {
			NVSDK_NGX_VULKAN_ReleaseFeature(s.retired[i].handle);
			s.retired[i] = s.retired.back();
			s.retired.pop_back();
		} else {
			i++;
		}
	}
}

NVSDK_NGX_FeatureDiscoveryInfo discovery_info(const NVSDK_NGX_FeatureCommonInfo *p_common, const wchar_t *p_data_dir) {
	NVSDK_NGX_FeatureDiscoveryInfo info = {};
	info.SDKVersion = NVSDK_NGX_Version_API;
	info.FeatureID = NVSDK_NGX_Feature_RayReconstruction;
	info.Identifier.IdentifierType = NVSDK_NGX_Application_Identifier_Type_Project_Id;
	info.Identifier.v.ProjectDesc.ProjectId = PROJECT_ID;
	info.Identifier.v.ProjectDesc.EngineType = NVSDK_NGX_ENGINE_TYPE_CUSTOM;
	info.Identifier.v.ProjectDesc.EngineVersion = ENGINE_VERSION;
	info.ApplicationDataPath = p_data_dir;
	info.FeatureInfo = p_common;
	return info;
}

// --- PtDenoiserApi ---------------------------------------------------------------------------------------------------

uint32_t instance_extensions(const char *const **r_names) {
	State &s = state();
	s.instance_extensions.clear();
	unsigned int instance_count = 0, device_count = 0;
	const char **instance_names = nullptr, **device_names = nullptr;
	if (NVSDK_NGX_SUCCEED(NVSDK_NGX_VULKAN_RequiredExtensions(&instance_count, &instance_names, &device_count, &device_names))) {
		for (unsigned int i = 0; i < instance_count; i++) {
			add_unique(s.instance_extensions, instance_names[i]);
		}
	}
	uint32_t count = 0;
	VkExtensionProperties *properties = nullptr;
	NVSDK_NGX_FeatureDiscoveryInfo info = discovery_info(nullptr, L".");
	if (NVSDK_NGX_SUCCEED(NVSDK_NGX_VULKAN_GetFeatureInstanceExtensionRequirements(&info, &count, &properties)) && properties) {
		for (uint32_t i = 0; i < count; i++) {
			add_unique(s.instance_extensions, properties[i].extensionName);
		}
	}
	*r_names = as_list(s.instance_extensions, s.instance_extension_list);
	return uint32_t(s.instance_extensions.size());
}

uint32_t device_extensions(void *p_instance, void *p_physical_device, PtDenoiserGetInstanceProcAddr, const char *const **r_names) {
	State &s = state();
	s.device_extensions.clear();
	unsigned int instance_count = 0, device_count = 0;
	const char **instance_names = nullptr, **device_names = nullptr;
	if (NVSDK_NGX_SUCCEED(NVSDK_NGX_VULKAN_RequiredExtensions(&instance_count, &instance_names, &device_count, &device_names))) {
		for (unsigned int i = 0; i < device_count; i++) {
			add_unique(s.device_extensions, device_names[i]);
		}
	}
	uint32_t count = 0;
	VkExtensionProperties *properties = nullptr;
	NVSDK_NGX_FeatureDiscoveryInfo info = discovery_info(nullptr, L".");
	if (NVSDK_NGX_SUCCEED(NVSDK_NGX_VULKAN_GetFeatureDeviceExtensionRequirements(static_cast<VkInstance>(p_instance),
				static_cast<VkPhysicalDevice>(p_physical_device), &info, &count, &properties)) &&
			properties) {
		for (uint32_t i = 0; i < count; i++) {
			add_unique(s.device_extensions, properties[i].extensionName);
		}
	}
	*r_names = as_list(s.device_extensions, s.device_extension_list);
	return uint32_t(s.device_extensions.size());
}

void shutdown_locked() {
	State &s = state();
	if (s.initialized) {
		release_retired(true);
		for (Feature &feature : s.features) {
			if (feature.handle) {
				NVSDK_NGX_VULKAN_ReleaseFeature(feature.handle);
			}
		}
		s.features.clear();
		if (s.parameters) {
			NVSDK_NGX_VULKAN_DestroyParameters(s.parameters);
			s.parameters = nullptr;
		}
		NVSDK_NGX_VULKAN_Shutdown1(s.device);
		log_line("shutdown after %llu evaluations", (unsigned long long)s.evaluations);
	}
	s.initialized = false;
	s.device = VK_NULL_HANDLE;
	if (s.log) {
		fclose(s.log);
		s.log = nullptr;
	}
}

uint32_t init(const PtDenoiserDeviceInfo *p_info, const char **r_message) {
	State &s = state();
	std::lock_guard<std::mutex> lock(s.mutex);
	shutdown_locked();
	s.message.clear();
	auto fail = [&](const char *p_why) -> uint32_t {
		s.message = std::string("DLSS Ray Reconstruction: ") + p_why;
		log_line("%s", s.message.c_str());
		*r_message = s.message.c_str();
		if (s.initialized) {
			shutdown_locked();
		} else if (s.log) {
			fclose(s.log);
			s.log = nullptr;
		}
		return 0;
	};
	if (!p_info || p_info->struct_size < sizeof(PtDenoiserDeviceInfo) || !p_info->device || !p_info->data_dir) {
		*r_message = "DLSS Ray Reconstruction: incomplete device info";
		return 0;
	}
	const std::string log_path = std::string(p_info->data_dir) + "/pt_denoiser_ngx.log";
	s.log = fopen(log_path.c_str(), "w");
	if (!(p_info->features & PT_DENOISER_FEATURE_BUFFER_DEVICE_ADDRESS)) {
		return fail("the device has no buffer device address");
	}

	// NGX writes its own logs to the per-user data folder and looks for the model library (nvngx_dlssd.dll or
	// libnvidia-ngx-dlssd.so.*) next to this plugin, then there, then in the driver.
	s.app_data_dir = widen(p_info->data_dir);
	s.search_dirs.clear();
	if (p_info->plugin_dir) {
		s.search_dirs.push_back(widen(p_info->plugin_dir));
	}
	s.search_dirs.push_back(s.app_data_dir);
	s.search_dir_list.clear();
	for (const std::wstring &dir : s.search_dirs) {
		s.search_dir_list.push_back(dir.c_str());
	}
	NVSDK_NGX_FeatureCommonInfo common = {};
	common.PathListInfo.Path = s.search_dir_list.data();
	common.PathListInfo.Length = unsigned(s.search_dir_list.size());
	common.LoggingInfo.LoggingCallback = ngx_log;
	common.LoggingInfo.MinimumLoggingLevel = NVSDK_NGX_LOGGING_LEVEL_ON;
	common.LoggingInfo.DisableOtherLoggingSinks = true;

	const NVSDK_NGX_Result result = NVSDK_NGX_VULKAN_Init_with_ProjectID(PROJECT_ID, NVSDK_NGX_ENGINE_TYPE_CUSTOM, ENGINE_VERSION,
			s.app_data_dir.c_str(), static_cast<VkInstance>(p_info->instance), static_cast<VkPhysicalDevice>(p_info->physical_device),
			static_cast<VkDevice>(p_info->device), reinterpret_cast<PFN_vkGetInstanceProcAddr>(p_info->get_instance_proc_addr),
			reinterpret_cast<PFN_vkGetDeviceProcAddr>(p_info->get_device_proc_addr), &common, NVSDK_NGX_Version_API);
	if (NVSDK_NGX_FAILED(result)) {
		log_line("NVSDK_NGX_VULKAN_Init_with_ProjectID: 0x%08x", unsigned(result));
		return fail("NGX did not start (driver too old or not an NVIDIA RTX device)");
	}
	s.initialized = true;
	s.device = static_cast<VkDevice>(p_info->device);

	if (NVSDK_NGX_FAILED(NVSDK_NGX_VULKAN_GetCapabilityParameters(&s.parameters)) || !s.parameters) {
		return fail("NGX gave no capability parameters");
	}
	int available = 0, needs_driver = 0, init_result = 0;
	unsigned int min_major = 0, min_minor = 0;
	NVSDK_NGX_Parameter_GetI(s.parameters, NVSDK_NGX_Parameter_SuperSamplingDenoising_Available, &available);
	NVSDK_NGX_Parameter_GetI(s.parameters, NVSDK_NGX_Parameter_SuperSamplingDenoising_NeedsUpdatedDriver, &needs_driver);
	NVSDK_NGX_Parameter_GetUI(s.parameters, NVSDK_NGX_Parameter_SuperSamplingDenoising_MinDriverVersionMajor, &min_major);
	NVSDK_NGX_Parameter_GetUI(s.parameters, NVSDK_NGX_Parameter_SuperSamplingDenoising_MinDriverVersionMinor, &min_minor);
	NVSDK_NGX_Parameter_GetI(s.parameters, NVSDK_NGX_Parameter_SuperSamplingDenoising_FeatureInitResult, &init_result);
	log_line("ray reconstruction available=%d needs_driver=%d min_driver=%u.%u init_result=0x%08x", available, needs_driver,
			min_major, min_minor, unsigned(init_result));
	if (needs_driver) {
		static char why[96];
		snprintf(why, sizeof(why), "needs NVIDIA driver %u.%u or newer", min_major, min_minor);
		return fail(why);
	}
	if (!available) {
		return fail("not available on this device or driver");
	}
	s.message = "DLSS Ray Reconstruction";
	*r_message = s.message.c_str();
	return PT_DENOISER_CAP_RAY_RECONSTRUCTION | PT_DENOISER_CAP_UPSCALE;
}

int32_t evaluate(const PtDenoiserFrame *p_frame) {
	State &s = state();
	std::lock_guard<std::mutex> lock(s.mutex);
	if (!s.initialized || !p_frame || p_frame->struct_size < sizeof(PtDenoiserFrame) || !p_frame->command_buffer ||
			!p_frame->color.view || !p_frame->output.view || !p_frame->depth.view || !p_frame->motion.view ||
			!p_frame->diffuse_albedo.view || !p_frame->specular_albedo.view || !p_frame->normal_roughness.view) {
		return 1;
	}
	s.evaluations++;
	release_retired(false);
	VkCommandBuffer cmd = static_cast<VkCommandBuffer>(p_frame->command_buffer);

	const int create_flags = NVSDK_NGX_DLSS_Feature_Flags_IsHDR | NVSDK_NGX_DLSS_Feature_Flags_MVLowRes |
			((p_frame->flags & PT_DENOISER_FRAME_DEPTH_INVERTED) ? NVSDK_NGX_DLSS_Feature_Flags_DepthInverted : 0);
	Feature *feature = nullptr;
	for (Feature &f : s.features) {
		if (f.view_key == p_frame->view_key) {
			feature = &f;
			break;
		}
	}
	if (!feature) {
		s.features.emplace_back();
		feature = &s.features.back();
		feature->view_key = p_frame->view_key;
	}
	bool fresh = false;
	if (!feature->handle || feature->render_width != p_frame->render_width || feature->render_height != p_frame->render_height ||
			feature->output_width != p_frame->output_width || feature->output_height != p_frame->output_height ||
			feature->create_flags != create_flags) {
		if (feature->handle) {
			s.retired.push_back({ feature->view_key, feature->handle, s.evaluations + RETIRE_AFTER_EVALUATIONS });
			feature->handle = nullptr;
		}
		if (feature->create_failed && !(p_frame->flags & PT_DENOISER_FRAME_RESET) &&
				feature->failed_render_width == p_frame->render_width && feature->failed_render_height == p_frame->render_height &&
				feature->failed_output_width == p_frame->output_width && feature->failed_output_height == p_frame->output_height &&
				feature->failed_create_flags == create_flags) {
			return 1;
		}
		NVSDK_NGX_DLSSD_Create_Params create = {};
		create.InDenoiseMode = NVSDK_NGX_DLSS_Denoise_Mode_DLUnified;
		create.InRoughnessMode = NVSDK_NGX_DLSS_Roughness_Mode_Packed;
		create.InUseHWDepth = NVSDK_NGX_DLSS_Depth_Type_HW;
		create.InWidth = p_frame->render_width;
		create.InHeight = p_frame->render_height;
		create.InTargetWidth = p_frame->output_width;
		create.InTargetHeight = p_frame->output_height;
		create.InPerfQualityValue = quality_for(*p_frame);
		create.InFeatureCreateFlags = create_flags;
		const NVSDK_NGX_Result result = NGX_VULKAN_CREATE_DLSSD_EXT1(s.device, cmd, 1, 1, &feature->handle, s.parameters, &create);
		if (NVSDK_NGX_FAILED(result) || !feature->handle) {
			feature->handle = nullptr;
			feature->create_failed = true;
			feature->failed_render_width = p_frame->render_width;
			feature->failed_render_height = p_frame->render_height;
			feature->failed_output_width = p_frame->output_width;
			feature->failed_output_height = p_frame->output_height;
			feature->failed_create_flags = create_flags;
			if (s.failures_logged++ < 8) {
				log_line("create %ux%u -> %ux%u failed: 0x%08x", p_frame->render_width, p_frame->render_height,
						p_frame->output_width, p_frame->output_height, unsigned(result));
			}
			return 1;
		}
		feature->render_width = p_frame->render_width;
		feature->render_height = p_frame->render_height;
		feature->output_width = p_frame->output_width;
		feature->output_height = p_frame->output_height;
		feature->create_flags = create_flags;
		feature->create_failed = false;
		fresh = true;
		log_line("view %llu: %ux%u -> %ux%u quality %d", (unsigned long long)p_frame->view_key, p_frame->render_width,
				p_frame->render_height, p_frame->output_width, p_frame->output_height, int(create.InPerfQualityValue));
	}

	NVSDK_NGX_Resource_VK color = image_resource(p_frame->color, false);
	NVSDK_NGX_Resource_VK output = image_resource(p_frame->output, true);
	NVSDK_NGX_Resource_VK depth = image_resource(p_frame->depth, false);
	NVSDK_NGX_Resource_VK motion = image_resource(p_frame->motion, false);
	NVSDK_NGX_Resource_VK diffuse = image_resource(p_frame->diffuse_albedo, false);
	NVSDK_NGX_Resource_VK specular = image_resource(p_frame->specular_albedo, false);
	NVSDK_NGX_Resource_VK normals = image_resource(p_frame->normal_roughness, false);
	NVSDK_NGX_Resource_VK specular_motion = image_resource(p_frame->specular_motion, false);
	float world_to_view[16], view_to_clip[16];
	memcpy(world_to_view, p_frame->world_to_view, sizeof(world_to_view));
	memcpy(view_to_clip, p_frame->view_to_clip, sizeof(view_to_clip));

	NVSDK_NGX_VK_DLSSD_Eval_Params eval = {};
	eval.pInColor = &color;
	eval.pInOutput = &output;
	eval.pInDepth = &depth;
	eval.pInMotionVectors = &motion;
	eval.pInDiffuseAlbedo = &diffuse;
	eval.pInSpecularAlbedo = &specular;
	eval.pInNormals = &normals;
	eval.pInRoughness = &normals; // Packed in the normals' alpha.
	eval.pInMotionVectorsReflections = p_frame->specular_motion.view ? &specular_motion : nullptr;
	eval.InJitterOffsetX = p_frame->jitter_x;
	eval.InJitterOffsetY = p_frame->jitter_y;
	eval.InRenderSubrectDimensions.Width = p_frame->render_width;
	eval.InRenderSubrectDimensions.Height = p_frame->render_height;
	eval.InReset = (fresh || (p_frame->flags & PT_DENOISER_FRAME_RESET)) ? 1 : 0;
	eval.InMVScaleX = p_frame->motion_scale_x;
	eval.InMVScaleY = p_frame->motion_scale_y;
	eval.pInWorldToViewMatrix = world_to_view;
	eval.pInViewToClipMatrix = view_to_clip;
	eval.InFrameTimeDeltaInMsec = p_frame->frame_time_ms;
	const NVSDK_NGX_Result result = NGX_VULKAN_EVALUATE_DLSSD_EXT(cmd, feature->handle, s.parameters, &eval);
	if (NVSDK_NGX_FAILED(result)) {
		if (s.failures_logged++ < 8) {
			log_line("evaluate failed: 0x%08x", unsigned(result));
		}
		return 1;
	}
	return 0;
}

void release_view(uint64_t p_view_key) {
	State &s = state();
	std::lock_guard<std::mutex> lock(s.mutex);
	// The engine calls this once no frame in flight uses the view, so the features it replaced
	// on resizes go now too, not after later evaluations that may never come.
	for (size_t i = 0; i < s.retired.size();) {
		if (s.retired[i].view_key == p_view_key) {
			NVSDK_NGX_VULKAN_ReleaseFeature(s.retired[i].handle);
			s.retired[i] = s.retired.back();
			s.retired.pop_back();
		} else {
			i++;
		}
	}
	for (size_t i = 0; i < s.features.size(); i++) {
		if (s.features[i].view_key == p_view_key) {
			if (s.features[i].handle) {
				NVSDK_NGX_VULKAN_ReleaseFeature(s.features[i].handle);
			}
			s.features[i] = s.features.back();
			s.features.pop_back();
			return;
		}
	}
}

void shutdown() {
	State &s = state();
	std::lock_guard<std::mutex> lock(s.mutex);
	shutdown_locked();
}

PtDenoiserApi make_api() {
	PtDenoiserApi api = {};
	api.struct_size = sizeof(PtDenoiserApi);
	api.api_version = PT_DENOISER_API_VERSION;
	api.name = "DLSS Ray Reconstruction";
	api.instance_extensions = instance_extensions;
	api.device_extensions = device_extensions;
	api.required_features = PT_DENOISER_FEATURE_BUFFER_DEVICE_ADDRESS;
	api.init = init;
	api.evaluate = evaluate;
	api.release_view = release_view;
	api.shutdown = shutdown;
	return api;
}

} // namespace

extern "C" PT_DENOISER_EXPORT const PtDenoiserApi *pt_denoiser_get_api(uint32_t p_engine_api_version) {
	static const PtDenoiserApi api = make_api();
	return p_engine_api_version == PT_DENOISER_API_VERSION ? &api : nullptr;
}
