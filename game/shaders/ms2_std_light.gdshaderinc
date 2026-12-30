// The field's lights through MS2Light and NiStandardMaterial (character_lit's header: light forms 1 and 2), one after another
// as the sun's. The shader that includes it gives specular_on and spec_power (ms2_char_light.gdshaderinc, or its own
// constants) and includes ms2_lights.gdshaderinc before it.

// MS2Light's specular with no view vector: the half vector is the light vector, so N.H is N.L; cut where N.L <= 0.
float std_spec(float ndl) {
	return ndl > 0.0 ? pow(max(1e-5, ndl), spec_power) : 0.0;
}

// NiStandardMaterial's specular: H = normalize(L + V), cut where N.L <= 0 (NiStandardMaterialNodeLibrary.cpp:2480-2504).
float ni_spec(vec3 l, vec3 n, vec3 v) {
	return dot(n, l) > 0.0 ? pow(max(1e-5, dot(n, normalize(l + v))), spec_power) : 0.0;
}

// One field light (rows r0-r5) through MS2Light or NiStandardMaterial (nis), as the sun's.
void ms2_std_light(vec3 p, vec3 n, vec3 v, bool nis, vec4 r0, vec4 r1, vec4 r2, vec4 r3, vec4 r4, vec4 r5,
		inout vec3 diffuse, inout vec3 ambient, inout vec3 spec_light) {
	vec3 pl;
	float att = ms2_light_at(p, r0, r1, r2, r3, r4, r5, pl);
	float pndl = dot(pl, n);
	float pi0 = max(pndl, 0.0);
	diffuse += r1.rgb * (pi0 * att);
	if (nis) {
		ambient += r2.rgb * att;
	} else {
		diffuse += r2.rgb * (1.0 - pi0);
	}
	if (specular_on) {
		spec_light += r3.rgb * ((nis ? ni_spec(pl, n, v) : std_spec(pndl)) * att);
	}
}

// The field's lights, each as ms2_std_light, up to ms2_light_count.
void ms2_std_lights(vec3 p, vec3 n, vec3 v, bool nis, inout vec3 diffuse, inout vec3 ambient, inout vec3 spec_light) {
	int count = int(ms2_light_count);
#if defined(STANDIN)
#elif defined(MS2_LIGHT_TABLE)
	for (int i = 0; i < count; i++) {
		ms2_std_light(p, n, v, nis, MS2_LIGHT_ROWS(i), diffuse, ambient, spec_light);
	}
#else
	if (count < 1) { return; }
	ms2_std_light(p, n, v, nis, ms2_l0_0, ms2_l0_1, ms2_l0_2, ms2_l0_3, ms2_l0_4, ms2_l0_5, diffuse, ambient, spec_light);
	if (count < 2) { return; }
	ms2_std_light(p, n, v, nis, ms2_l1_0, ms2_l1_1, ms2_l1_2, ms2_l1_3, ms2_l1_4, ms2_l1_5, diffuse, ambient, spec_light);
	if (count < 3) { return; }
	ms2_std_light(p, n, v, nis, ms2_l2_0, ms2_l2_1, ms2_l2_2, ms2_l2_3, ms2_l2_4, ms2_l2_5, diffuse, ambient, spec_light);
	if (count < 4) { return; }
	ms2_std_light(p, n, v, nis, ms2_l3_0, ms2_l3_1, ms2_l3_2, ms2_l3_3, ms2_l3_4, ms2_l3_5, diffuse, ambient, spec_light);
	if (count < 5) { return; }
	ms2_std_light(p, n, v, nis, ms2_l4_0, ms2_l4_1, ms2_l4_2, ms2_l4_3, ms2_l4_4, ms2_l4_5, diffuse, ambient, spec_light);
	if (count < 6) { return; }
	ms2_std_light(p, n, v, nis, ms2_l5_0, ms2_l5_1, ms2_l5_2, ms2_l5_3, ms2_l5_4, ms2_l5_5, diffuse, ambient, spec_light);
	if (count < 7) { return; }
	ms2_std_light(p, n, v, nis, ms2_l6_0, ms2_l6_1, ms2_l6_2, ms2_l6_3, ms2_l6_4, ms2_l6_5, diffuse, ambient, spec_light);
	if (count < 8) { return; }
	ms2_std_light(p, n, v, nis, ms2_l7_0, ms2_l7_1, ms2_l7_2, ms2_l7_3, ms2_l7_4, ms2_l7_5, diffuse, ambient, spec_light);
	if (count < 9) { return; }
	ms2_std_light(p, n, v, nis, ms2_l8_0, ms2_l8_1, ms2_l8_2, ms2_l8_3, ms2_l8_4, ms2_l8_5, diffuse, ambient, spec_light);
	if (count < 10) { return; }
	ms2_std_light(p, n, v, nis, ms2_l9_0, ms2_l9_1, ms2_l9_2, ms2_l9_3, ms2_l9_4, ms2_l9_5, diffuse, ambient, spec_light);
	if (count < 11) { return; }
	ms2_std_light(p, n, v, nis, ms2_l10_0, ms2_l10_1, ms2_l10_2, ms2_l10_3, ms2_l10_4, ms2_l10_5, diffuse, ambient, spec_light);
	if (count < 12) { return; }
	ms2_std_light(p, n, v, nis, ms2_l11_0, ms2_l11_1, ms2_l11_2, ms2_l11_3, ms2_l11_4, ms2_l11_5, diffuse, ambient, spec_light);
	if (count < 13) { return; }
	ms2_std_light(p, n, v, nis, ms2_l12_0, ms2_l12_1, ms2_l12_2, ms2_l12_3, ms2_l12_4, ms2_l12_5, diffuse, ambient, spec_light);
	if (count < 14) { return; }
	ms2_std_light(p, n, v, nis, ms2_l13_0, ms2_l13_1, ms2_l13_2, ms2_l13_3, ms2_l13_4, ms2_l13_5, diffuse, ambient, spec_light);
	if (count < 15) { return; }
	ms2_std_light(p, n, v, nis, ms2_l14_0, ms2_l14_1, ms2_l14_2, ms2_l14_3, ms2_l14_4, ms2_l14_5, diffuse, ambient, spec_light);
	if (count < 16) { return; }
	ms2_std_light(p, n, v, nis, ms2_l15_0, ms2_l15_1, ms2_l15_2, ms2_l15_3, ms2_l15_4, ms2_l15_5, diffuse, ambient, spec_light);
	if (count < 17) { return; }
	ms2_std_light(p, n, v, nis, ms2_l16_0, ms2_l16_1, ms2_l16_2, ms2_l16_3, ms2_l16_4, ms2_l16_5, diffuse, ambient, spec_light);
	if (count < 18) { return; }
	ms2_std_light(p, n, v, nis, ms2_l17_0, ms2_l17_1, ms2_l17_2, ms2_l17_3, ms2_l17_4, ms2_l17_5, diffuse, ambient, spec_light);
	if (count < 19) { return; }
	ms2_std_light(p, n, v, nis, ms2_l18_0, ms2_l18_1, ms2_l18_2, ms2_l18_3, ms2_l18_4, ms2_l18_5, diffuse, ambient, spec_light);
	if (count < 20) { return; }
	ms2_std_light(p, n, v, nis, ms2_l19_0, ms2_l19_1, ms2_l19_2, ms2_l19_3, ms2_l19_4, ms2_l19_5, diffuse, ambient, spec_light);
	if (count < 21) { return; }
	ms2_std_light(p, n, v, nis, ms2_l20_0, ms2_l20_1, ms2_l20_2, ms2_l20_3, ms2_l20_4, ms2_l20_5, diffuse, ambient, spec_light);
	if (count < 22) { return; }
	ms2_std_light(p, n, v, nis, ms2_l21_0, ms2_l21_1, ms2_l21_2, ms2_l21_3, ms2_l21_4, ms2_l21_5, diffuse, ambient, spec_light);
	if (count < 23) { return; }
	ms2_std_light(p, n, v, nis, ms2_l22_0, ms2_l22_1, ms2_l22_2, ms2_l22_3, ms2_l22_4, ms2_l22_5, diffuse, ambient, spec_light);
	if (count < 24) { return; }
	ms2_std_light(p, n, v, nis, ms2_l23_0, ms2_l23_1, ms2_l23_2, ms2_l23_3, ms2_l23_4, ms2_l23_5, diffuse, ambient, spec_light);
#endif
}
