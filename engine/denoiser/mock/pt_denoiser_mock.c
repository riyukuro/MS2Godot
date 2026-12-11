/* Mock path tracing denoiser plugin: copies the noisy colour into the output with a small
 * compute shader (bilinear when the output is larger), so the engine's plugin load, device
 * extension, callback and history paths can be run without any vendor SDK.
 *
 * Environment (read at init):
 *   PT_DENOISER_MOCK_CAPS  capability bits to report (default 3: ray reconstruction + upscale;
 *                          0 makes init fail, for the "loaded but not usable" path)
 *   PT_DENOISER_MOCK_TINT  1 darkens green and blue in the output, to see in a shot that it ran
 *   PT_DENOISER_MOCK_FAIL_AFTER  N > 0: every evaluation after the first N fails (records nothing, returns 1),
 *                          for the engine's fallback after failed evaluations
 * On shutdown it writes pt_denoiser_mock.log in the data folder: frames, resets, releases, rejected and failed
 * evaluations.
 *
 * Only the few Vulkan types it uses are declared here, so it builds with any C compiler and no
 * Vulkan headers. */

#include "../pt_denoiser_api.h"

#include <stddef.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#include "copy_spv.h"

/* --- the Vulkan subset (vulkan_core.h values) ------------------------------------------- */

typedef int32_t VkResult;
typedef uint32_t VkBool32;
typedef uint32_t VkFlags;
typedef void *VkDevice;
typedef void *VkCommandBuffer;
typedef uint64_t VkHandle; /* every non-dispatchable handle */

enum {
	VK_SUCCESS = 0,
	VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO = 16,
	VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO = 18,
	VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_CREATE_INFO = 29,
	VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO = 30,
	VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO = 31,
	VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO = 32,
	VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET = 35,
	VK_FILTER_LINEAR = 1,
	VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE = 2,
	VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER = 1,
	VK_DESCRIPTOR_TYPE_STORAGE_IMAGE = 3,
	VK_SHADER_STAGE_COMPUTE_BIT = 0x20,
	VK_PIPELINE_BIND_POINT_COMPUTE = 1,
	VK_IMAGE_LAYOUT_GENERAL = 1,
	VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL = 5,
	VK_DESCRIPTOR_SET_LAYOUT_CREATE_PUSH_DESCRIPTOR_BIT_KHR = 0x1,
};

typedef struct VkSamplerCreateInfo {
	int32_t sType;
	const void *pNext;
	VkFlags flags;
	int32_t magFilter;
	int32_t minFilter;
	int32_t mipmapMode;
	int32_t addressModeU;
	int32_t addressModeV;
	int32_t addressModeW;
	float mipLodBias;
	VkBool32 anisotropyEnable;
	float maxAnisotropy;
	VkBool32 compareEnable;
	int32_t compareOp;
	float minLod;
	float maxLod;
	int32_t borderColor;
	VkBool32 unnormalizedCoordinates;
} VkSamplerCreateInfo;

typedef struct VkDescriptorSetLayoutBinding {
	uint32_t binding;
	int32_t descriptorType;
	uint32_t descriptorCount;
	VkFlags stageFlags;
	const VkHandle *pImmutableSamplers;
} VkDescriptorSetLayoutBinding;

typedef struct VkDescriptorSetLayoutCreateInfo {
	int32_t sType;
	const void *pNext;
	VkFlags flags;
	uint32_t bindingCount;
	const VkDescriptorSetLayoutBinding *pBindings;
} VkDescriptorSetLayoutCreateInfo;

typedef struct VkPushConstantRange {
	VkFlags stageFlags;
	uint32_t offset;
	uint32_t size;
} VkPushConstantRange;

typedef struct VkPipelineLayoutCreateInfo {
	int32_t sType;
	const void *pNext;
	VkFlags flags;
	uint32_t setLayoutCount;
	const VkHandle *pSetLayouts;
	uint32_t pushConstantRangeCount;
	const VkPushConstantRange *pPushConstantRanges;
} VkPipelineLayoutCreateInfo;

typedef struct VkShaderModuleCreateInfo {
	int32_t sType;
	const void *pNext;
	VkFlags flags;
	size_t codeSize;
	const uint32_t *pCode;
} VkShaderModuleCreateInfo;

typedef struct VkPipelineShaderStageCreateInfo {
	int32_t sType;
	const void *pNext;
	VkFlags flags;
	VkFlags stage;
	VkHandle module;
	const char *pName;
	const void *pSpecializationInfo;
} VkPipelineShaderStageCreateInfo;

typedef struct VkComputePipelineCreateInfo {
	int32_t sType;
	const void *pNext;
	VkFlags flags;
	VkPipelineShaderStageCreateInfo stage;
	VkHandle layout;
	VkHandle basePipelineHandle;
	int32_t basePipelineIndex;
} VkComputePipelineCreateInfo;

typedef struct VkDescriptorImageInfo {
	VkHandle sampler;
	VkHandle imageView;
	int32_t imageLayout;
} VkDescriptorImageInfo;

typedef struct VkWriteDescriptorSet {
	int32_t sType;
	const void *pNext;
	VkHandle dstSet;
	uint32_t dstBinding;
	uint32_t dstArrayElement;
	uint32_t descriptorCount;
	int32_t descriptorType;
	const VkDescriptorImageInfo *pImageInfo;
	const void *pBufferInfo;
	const VkHandle *pTexelBufferView;
} VkWriteDescriptorSet;

typedef VkResult (*PFN_vkCreateSampler)(VkDevice, const VkSamplerCreateInfo *, const void *, VkHandle *);
typedef void (*PFN_vkDestroySampler)(VkDevice, VkHandle, const void *);
typedef VkResult (*PFN_vkCreateDescriptorSetLayout)(VkDevice, const VkDescriptorSetLayoutCreateInfo *, const void *, VkHandle *);
typedef void (*PFN_vkDestroyDescriptorSetLayout)(VkDevice, VkHandle, const void *);
typedef VkResult (*PFN_vkCreatePipelineLayout)(VkDevice, const VkPipelineLayoutCreateInfo *, const void *, VkHandle *);
typedef void (*PFN_vkDestroyPipelineLayout)(VkDevice, VkHandle, const void *);
typedef VkResult (*PFN_vkCreateShaderModule)(VkDevice, const VkShaderModuleCreateInfo *, const void *, VkHandle *);
typedef void (*PFN_vkDestroyShaderModule)(VkDevice, VkHandle, const void *);
typedef VkResult (*PFN_vkCreateComputePipelines)(VkDevice, VkHandle, uint32_t, const VkComputePipelineCreateInfo *, const void *, VkHandle *);
typedef void (*PFN_vkDestroyPipeline)(VkDevice, VkHandle, const void *);
typedef void (*PFN_vkCmdBindPipeline)(VkCommandBuffer, int32_t, VkHandle);
typedef void (*PFN_vkCmdPushDescriptorSetKHR)(VkCommandBuffer, int32_t, VkHandle, uint32_t, uint32_t, const VkWriteDescriptorSet *);
typedef void (*PFN_vkCmdPushConstants)(VkCommandBuffer, VkHandle, VkFlags, uint32_t, uint32_t, const void *);
typedef void (*PFN_vkCmdDispatch)(VkCommandBuffer, uint32_t, uint32_t, uint32_t);

/* --- state -------------------------------------------------------------------------------- */

static const char *const device_extension_names[] = { "VK_KHR_push_descriptor" };

static struct {
	VkDevice device;
	PFN_vkDestroySampler destroy_sampler;
	PFN_vkDestroyDescriptorSetLayout destroy_set_layout;
	PFN_vkDestroyPipelineLayout destroy_pipeline_layout;
	PFN_vkDestroyShaderModule destroy_shader_module;
	PFN_vkDestroyPipeline destroy_pipeline;
	PFN_vkCmdBindPipeline cmd_bind_pipeline;
	PFN_vkCmdPushDescriptorSetKHR cmd_push_descriptor_set;
	PFN_vkCmdPushConstants cmd_push_constants;
	PFN_vkCmdDispatch cmd_dispatch;
	VkHandle sampler;
	VkHandle set_layout;
	VkHandle pipeline_layout;
	VkHandle shader_module;
	VkHandle pipeline;
	uint32_t tint;
	uint64_t fail_after;
	char log_path[4096];
	uint64_t frames;
	uint64_t upscaled_frames;
	uint64_t resets;
	uint64_t releases;
	uint64_t rejected;
	uint64_t failed;
} mock;

static uint32_t mock_instance_extensions(const char *const **r_names) {
	*r_names = NULL;
	return 0;
}

static uint32_t mock_device_extensions(void *instance, void *physical_device, PtDenoiserGetInstanceProcAddr get_instance_proc_addr, const char *const **r_names) {
	(void)instance;
	(void)physical_device;
	(void)get_instance_proc_addr;
	*r_names = device_extension_names;
	return 1;
}

static void mock_destroy_objects(void) {
	if (mock.pipeline && mock.destroy_pipeline) {
		mock.destroy_pipeline(mock.device, mock.pipeline, NULL);
	}
	if (mock.shader_module && mock.destroy_shader_module) {
		mock.destroy_shader_module(mock.device, mock.shader_module, NULL);
	}
	if (mock.pipeline_layout && mock.destroy_pipeline_layout) {
		mock.destroy_pipeline_layout(mock.device, mock.pipeline_layout, NULL);
	}
	if (mock.set_layout && mock.destroy_set_layout) {
		mock.destroy_set_layout(mock.device, mock.set_layout, NULL);
	}
	if (mock.sampler && mock.destroy_sampler) {
		mock.destroy_sampler(mock.device, mock.sampler, NULL);
	}
	mock.pipeline = mock.shader_module = mock.pipeline_layout = mock.set_layout = mock.sampler = 0;
}

static uint32_t mock_init(const PtDenoiserDeviceInfo *info, const char **r_message) {
	const char *caps_env = getenv("PT_DENOISER_MOCK_CAPS");
	const char *tint_env = getenv("PT_DENOISER_MOCK_TINT");
	const char *fail_env = getenv("PT_DENOISER_MOCK_FAIL_AFTER");
	const uint32_t caps = caps_env ? (uint32_t)strtoul(caps_env, NULL, 0) : (PT_DENOISER_CAP_RAY_RECONSTRUCTION | PT_DENOISER_CAP_UPSCALE);
	memset(&mock, 0, sizeof(mock));
	mock.tint = (tint_env && tint_env[0] == '1') ? 1u : 0u;
	mock.fail_after = fail_env ? (uint64_t)strtoull(fail_env, NULL, 0) : 0u;
	if (info->data_dir) {
		snprintf(mock.log_path, sizeof(mock.log_path), "%s/pt_denoiser_mock.log", info->data_dir);
	}
	if (caps == 0) {
		*r_message = "mock: capabilities set to 0";
		return 0;
	}
	if (info->struct_size < sizeof(PtDenoiserDeviceInfo) || !info->device || !info->get_device_proc_addr) {
		*r_message = "mock: incomplete device info";
		return 0;
	}

	VkDevice device = (VkDevice)info->device;
	mock.device = device;
#define MOCK_PROC(type, name) ((type)info->get_device_proc_addr(device, name))
	PFN_vkCreateSampler create_sampler = MOCK_PROC(PFN_vkCreateSampler, "vkCreateSampler");
	PFN_vkCreateDescriptorSetLayout create_set_layout = MOCK_PROC(PFN_vkCreateDescriptorSetLayout, "vkCreateDescriptorSetLayout");
	PFN_vkCreatePipelineLayout create_pipeline_layout = MOCK_PROC(PFN_vkCreatePipelineLayout, "vkCreatePipelineLayout");
	PFN_vkCreateShaderModule create_shader_module = MOCK_PROC(PFN_vkCreateShaderModule, "vkCreateShaderModule");
	PFN_vkCreateComputePipelines create_pipelines = MOCK_PROC(PFN_vkCreateComputePipelines, "vkCreateComputePipelines");
	mock.destroy_sampler = MOCK_PROC(PFN_vkDestroySampler, "vkDestroySampler");
	mock.destroy_set_layout = MOCK_PROC(PFN_vkDestroyDescriptorSetLayout, "vkDestroyDescriptorSetLayout");
	mock.destroy_pipeline_layout = MOCK_PROC(PFN_vkDestroyPipelineLayout, "vkDestroyPipelineLayout");
	mock.destroy_shader_module = MOCK_PROC(PFN_vkDestroyShaderModule, "vkDestroyShaderModule");
	mock.destroy_pipeline = MOCK_PROC(PFN_vkDestroyPipeline, "vkDestroyPipeline");
	mock.cmd_bind_pipeline = MOCK_PROC(PFN_vkCmdBindPipeline, "vkCmdBindPipeline");
	mock.cmd_push_descriptor_set = MOCK_PROC(PFN_vkCmdPushDescriptorSetKHR, "vkCmdPushDescriptorSetKHR");
	mock.cmd_push_constants = MOCK_PROC(PFN_vkCmdPushConstants, "vkCmdPushConstants");
	mock.cmd_dispatch = MOCK_PROC(PFN_vkCmdDispatch, "vkCmdDispatch");
#undef MOCK_PROC
	if (!create_sampler || !create_set_layout || !create_pipeline_layout || !create_shader_module || !create_pipelines ||
			!mock.destroy_sampler || !mock.destroy_set_layout || !mock.destroy_pipeline_layout || !mock.destroy_shader_module ||
			!mock.destroy_pipeline || !mock.cmd_bind_pipeline || !mock.cmd_push_descriptor_set || !mock.cmd_push_constants || !mock.cmd_dispatch) {
		*r_message = "mock: a Vulkan function is missing (push descriptors off?)";
		return 0;
	}

	VkSamplerCreateInfo sampler_info;
	memset(&sampler_info, 0, sizeof(sampler_info));
	sampler_info.sType = VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO;
	sampler_info.magFilter = VK_FILTER_LINEAR;
	sampler_info.minFilter = VK_FILTER_LINEAR;
	sampler_info.addressModeU = VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE;
	sampler_info.addressModeV = VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE;
	sampler_info.addressModeW = VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE;
	sampler_info.maxAnisotropy = 1.0f;

	VkDescriptorSetLayoutBinding bindings[2];
	memset(bindings, 0, sizeof(bindings));
	bindings[0].binding = 0;
	bindings[0].descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
	bindings[0].descriptorCount = 1;
	bindings[0].stageFlags = VK_SHADER_STAGE_COMPUTE_BIT;
	bindings[1].binding = 1;
	bindings[1].descriptorType = VK_DESCRIPTOR_TYPE_STORAGE_IMAGE;
	bindings[1].descriptorCount = 1;
	bindings[1].stageFlags = VK_SHADER_STAGE_COMPUTE_BIT;
	VkDescriptorSetLayoutCreateInfo set_layout_info;
	memset(&set_layout_info, 0, sizeof(set_layout_info));
	set_layout_info.sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO;
	set_layout_info.flags = VK_DESCRIPTOR_SET_LAYOUT_CREATE_PUSH_DESCRIPTOR_BIT_KHR;
	set_layout_info.bindingCount = 2;
	set_layout_info.pBindings = bindings;

	VkPushConstantRange push_range = { VK_SHADER_STAGE_COMPUTE_BIT, 0, 16 };

	VkShaderModuleCreateInfo module_info;
	memset(&module_info, 0, sizeof(module_info));
	module_info.sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO;
	module_info.codeSize = sizeof(copy_spv);
	module_info.pCode = copy_spv;

	if (create_sampler(device, &sampler_info, NULL, &mock.sampler) != VK_SUCCESS ||
			create_set_layout(device, &set_layout_info, NULL, &mock.set_layout) != VK_SUCCESS) {
		mock_destroy_objects();
		*r_message = "mock: could not create the sampler or descriptor layout";
		return 0;
	}
	VkPipelineLayoutCreateInfo pipeline_layout_info;
	memset(&pipeline_layout_info, 0, sizeof(pipeline_layout_info));
	pipeline_layout_info.sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO;
	pipeline_layout_info.setLayoutCount = 1;
	pipeline_layout_info.pSetLayouts = &mock.set_layout;
	pipeline_layout_info.pushConstantRangeCount = 1;
	pipeline_layout_info.pPushConstantRanges = &push_range;
	if (create_pipeline_layout(device, &pipeline_layout_info, NULL, &mock.pipeline_layout) != VK_SUCCESS ||
			create_shader_module(device, &module_info, NULL, &mock.shader_module) != VK_SUCCESS) {
		mock_destroy_objects();
		*r_message = "mock: could not create the pipeline layout or shader";
		return 0;
	}
	VkComputePipelineCreateInfo pipeline_info;
	memset(&pipeline_info, 0, sizeof(pipeline_info));
	pipeline_info.sType = VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_CREATE_INFO;
	pipeline_info.stage.sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO;
	pipeline_info.stage.stage = VK_SHADER_STAGE_COMPUTE_BIT;
	pipeline_info.stage.module = mock.shader_module;
	pipeline_info.stage.pName = "main";
	pipeline_info.layout = mock.pipeline_layout;
	pipeline_info.basePipelineIndex = -1;
	if (create_pipelines(device, 0, 1, &pipeline_info, NULL, &mock.pipeline) != VK_SUCCESS) {
		mock_destroy_objects();
		*r_message = "mock: could not create the pipeline";
		return 0;
	}
	*r_message = mock.tint ? "mock copy, tinted" : "mock copy";
	return caps;
}

static int frame_image_ok(const PtDenoiserImage *image) {
	return image->image != 0 && image->view != 0 && image->width > 0 && image->height > 0;
}

static int32_t mock_evaluate(const PtDenoiserFrame *frame) {
	if (!mock.pipeline || frame->struct_size < sizeof(PtDenoiserFrame) || !frame->command_buffer ||
			!frame_image_ok(&frame->color) || !frame_image_ok(&frame->output) || !frame_image_ok(&frame->depth) ||
			!frame_image_ok(&frame->motion) || !frame_image_ok(&frame->diffuse_albedo) ||
			!frame_image_ok(&frame->specular_albedo) || !frame_image_ok(&frame->normal_roughness) ||
			frame->output.width != frame->output_width || frame->output.height != frame->output_height ||
			frame->color.width != frame->render_width || frame->color.height != frame->render_height) {
		mock.rejected++;
		return 1;
	}
	if (mock.fail_after > 0 && mock.frames >= mock.fail_after) {
		mock.failed++;
		return 1;
	}
	VkCommandBuffer cmd = (VkCommandBuffer)frame->command_buffer;
	VkDescriptorImageInfo images[2];
	memset(images, 0, sizeof(images));
	images[0].sampler = mock.sampler;
	images[0].imageView = frame->color.view;
	images[0].imageLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
	images[1].imageView = frame->output.view;
	images[1].imageLayout = VK_IMAGE_LAYOUT_GENERAL;
	VkWriteDescriptorSet writes[2];
	memset(writes, 0, sizeof(writes));
	for (uint32_t i = 0; i < 2; i++) {
		writes[i].sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET;
		writes[i].dstBinding = i;
		writes[i].descriptorCount = 1;
		writes[i].descriptorType = i == 0 ? VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER : VK_DESCRIPTOR_TYPE_STORAGE_IMAGE;
		writes[i].pImageInfo = &images[i];
	}
	const uint32_t push[4] = { frame->output_width, frame->output_height, mock.tint, 0 };
	mock.cmd_bind_pipeline(cmd, VK_PIPELINE_BIND_POINT_COMPUTE, mock.pipeline);
	mock.cmd_push_descriptor_set(cmd, VK_PIPELINE_BIND_POINT_COMPUTE, mock.pipeline_layout, 0, 2, writes);
	mock.cmd_push_constants(cmd, mock.pipeline_layout, VK_SHADER_STAGE_COMPUTE_BIT, 0, sizeof(push), push);
	mock.cmd_dispatch(cmd, (frame->output_width + 7) / 8, (frame->output_height + 7) / 8, 1);

	mock.frames++;
	if (frame->output_width != frame->render_width || frame->output_height != frame->render_height) {
		mock.upscaled_frames++;
	}
	if (frame->flags & PT_DENOISER_FRAME_RESET) {
		mock.resets++;
	}
	return 0;
}

static void mock_release_view(uint64_t view_key) {
	(void)view_key;
	mock.releases++;
}

static void mock_shutdown(void) {
	mock_destroy_objects();
	if (mock.log_path[0]) {
		FILE *log = fopen(mock.log_path, "w");
		if (log) {
			fprintf(log, "frames=%llu upscaled=%llu resets=%llu releases=%llu rejected=%llu failed=%llu\n",
					(unsigned long long)mock.frames, (unsigned long long)mock.upscaled_frames,
					(unsigned long long)mock.resets, (unsigned long long)mock.releases,
					(unsigned long long)mock.rejected, (unsigned long long)mock.failed);
			fclose(log);
		}
	}
}

static const PtDenoiserApi mock_api = {
	sizeof(PtDenoiserApi),
	PT_DENOISER_API_VERSION,
	"mock",
	mock_instance_extensions,
	mock_device_extensions,
	0,
	mock_init,
	mock_evaluate,
	mock_release_view,
	mock_shutdown,
};

PT_DENOISER_EXPORT const PtDenoiserApi *pt_denoiser_get_api(uint32_t engine_api_version) {
	return engine_api_version == PT_DENOISER_API_VERSION ? &mock_api : NULL;
}
