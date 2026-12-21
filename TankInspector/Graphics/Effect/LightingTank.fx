float3 cameraPosition = {0,0,-7};
	float specularHardness = 48;

struct Lighting
{
	float3 Diffuse;
	float3 Specular;
};

struct PointLight
{
	float3 position;
	float3 diffuseColor;
	float  diffusePower;
	float3 specularColor;
	float  specularPower;
};

struct DirectionalLight
{
	float3 Direction;
	float3 diffuseColor;
	float  diffusePower;
	float3 specularColor;
	float  specularPower;
};

Lighting GetPointLight( PointLight light, float3 pos3D, float3 viewDir, float3 normal )
{
	Lighting OUT;
	if( light.diffusePower > 0 )
	{
		float3 lightDir = light.position - pos3D; //3D position in space of the surface
			float distance = length( lightDir );
		lightDir = lightDir / distance; // = normalize( lightDir );
		distance = distance * distance; //This line may be optimised using Inverse square root

		//Intensity of the diffuse light. Saturate to keep within the 0-1 range.
		float NdotL = dot( normal, lightDir );
		float intensity = saturate( NdotL );

		// Calculate the diffuse light factoring in light color, power and the attenuation
		OUT.Diffuse = intensity * light.diffuseColor * light.diffusePower / distance; 

		//Calculate the half vector between the light vector and the view vector.
		//This is faster than calculating the actual reflective vector.
		float3 H = normalize( lightDir + viewDir );

			//Intensity of the specular light
			float NdotH = dot( normal, H );
		intensity = pow( saturate( NdotH ), specularHardness );

		//Sum up the specular light factoring
		OUT.Specular = intensity * light.specularColor * light.specularPower / distance; 
	}
	return OUT;
}





Lighting GetDirectionalLight(DirectionalLight light, float3 viewDir, float3 normal )
{
	Lighting OUT;
	if( light.diffusePower > 0 )
	{
		float3 lightDir = normalize(light.Direction);

			//Intensity of the diffuse light. Saturate to keep within the 0-1 range.
			float NdotL = dot( -normal, lightDir );
		float intensity = saturate( NdotL );

		// Calculate the diffuse light factoring in light color, power and the attenuation
		OUT.Diffuse = intensity * light.diffuseColor * light.diffusePower; 

		//Calculate the half vector between the light vector and the view vector.
		//This is faster than calculating the actual reflective vector.
		float3 H = normalize( lightDir + normalize(viewDir) );

			//Intensity of the specular light
			float NdotH = dot(-normal, H );
		intensity = pow( saturate( NdotH ), specularHardness );

		//Sum up the specular light factoring
		OUT.Specular = intensity * light.specularColor * light.specularPower ; 
	}
	return OUT;
}


//PointLight light1 = { float3(0,5,0), float3(1,1,1),40,float3(1,1,1), 40 }; 
DirectionalLight mainLight = {float3(0.12,-1.1,0.55), float3(0.88,0.92,0.94),1.0,float3(1,1,1),0.8};  //main light

DirectionalLight sideLight = {float3(1,-0.5,0.2), float3(1.0,0.95,0.9),0.73,float3(1,1,1),0.1};  //side light

//DirectionalLight sideLight = {float3(1,0,0), float3(1.0,0.95,0.9),3.0,float3(1,1,1),1};  //side light

DirectionalLight fillLight = {float3(-0.5,0.1,0), float3(0.94,1.0,0.93),0.2,float3(1,1,1),0.05};  //fill light

DirectionalLight highLight = {float3(0.05,0.0,0.5), float3(1.0,1.0,1.00),0.4,float3(0.8,0.85,0.93),1.2};  //high light

// texture we are rendering
sampler2D diffuseSampler : register(S0)=
	sampler_state
{
	MinFilter = Linear;
	MagFilter = Linear;
	MipFilter = Linear;

	AddressU = Wrap;
	AddressV = Wrap;
};

sampler2D normalSampler : register(S1)=
	sampler_state
{
	MAGFILTER = Linear;
	MINFILTER = Linear;
	MIPFILTER = Linear;
	AddressU = Wrap;
	AddressV = Wrap;
};

sampler2D positionSampler : register(S2)=
	sampler_state
{
	MAGFILTER = POINT;
	MINFILTER = POINT;
	MIPFILTER = NONE;
	AddressU = Wrap;
	AddressV = Wrap;
};

sampler2D randomSampler : register(S3)=
	sampler_state
{
	MAGFILTER = POINT;
	MINFILTER = POINT;
	MIPFILTER = NONE;
	AddressU = Wrap;
	AddressV = Wrap;
};

sampler1D armorColorSampler : register(S4)=
	sampler_state
{
	AddressU = Clamp;
};
bool useSSAO;
float random_size;  
float g_sample_rad = 0.5;  
float g_intensity = 1.0;  
float g_scale = 1.0;  
float g_bias = 0.3; 
int g_haltonIterations = 32;
const float2 g_halton[32] = 			
{
	float2(-0.353553, 0.612372),
	float2(-0.25, -0.433013),
	float2(0.663414, 0.55667),
	float2(-0.332232, 0.120922),
	float2(0.137281, -0.778559),
	float2(0.106337, 0.603069),
	float2(-0.879002, -0.319931),
	float2(0.191511, -0.160697),
	float2(0.729784, 0.172962),
	float2(-0.383621, 0.406614),
	float2(-0.258521, -0.86352),
	float2(0.258577, 0.34733),
	float2(-0.82355, 0.0962588),
	float2(0.261982, -0.607343),
	float2(-0.0562987, 0.966608),
	float2(-0.147695, -0.0971404),
	float2(0.651341, -0.327115),
	float2(0.47392, 0.238012),
	float2(-0.738474, 0.485702),
	float2(-0.0229837, -0.394616),
	float2(0.320861, 0.74384),
	float2(-0.633068, -0.0739953),
	float2(0.568478, -0.763598),
	float2(-0.0878153, 0.293323),
	float2(-0.528785, -0.560479),
	float2(0.570498, -0.13521),
	float2(0.915797, 0.0711813),
	float2(-0.264538, 0.385706),
	float2(-0.365725, -0.76485),
	float2(0.488794, 0.479406),
	float2(-0.948199, 0.263949),
	float2(0.0311802, -0.121049)			
};  

float3 getPosition(in float2 uv)  
{  
	return tex2D(positionSampler,uv).xyz;  
}  

float2 getRandom(in float2 uv)  
{  
	return normalize(tex2D(randomSampler,uv*8).xy * 2.0f - 1.0f);  
}  

float doAmbientOcclusion(in float2 tcoord,in float2 uv, in float3 p, in float3 cnorm )  
{  
	float3 diff = getPosition(tcoord + uv) - p;  
		const float3 v = normalize(diff);  
	const float d = length(diff)*g_scale;  
	return max(0.0,dot(cnorm,v)-g_bias)*(1.0/(1.0+d))*g_intensity;  
}  

struct VertexShaderInput
{
	float3 Position : POSITION0;
	float2 UV : TEXCOORD0;
};

struct VertexShaderOutput
{
	float4 Position : POSITION0;
	float2 UV : TEXCOORD0;
};

VertexShaderOutput VertexShaderFunction(VertexShaderInput input)
{
	VertexShaderOutput output;
	output.Position = float4(input.Position,1);
	output.UV = input.UV;
	return output;
}
struct PixelShaderOutput
{
	float4 Color : COLOR0;
};

// ---------------------------------------------------------------------------------------------------------
// Physically based lighting (GGX / Smith / Schlick) for WoT "PBS" materials.
// Inputs from the G-buffer: albedo (linear) + gloss, normal + metallic, position + ambient occlusion.
// Reflections come from a procedural studio environment, so metal surfaces reflect something instead of
// rendering black. Output is tone mapped (ACES fit) and gamma encoded.
// ---------------------------------------------------------------------------------------------------------
static const float PI = 3.14159265;

// Rebalanced against tanks.gg with an offline reference render of these same maths (ti_shade.py): a strong key
// light from the upper left that casts shadows, less flat ambient, lower exposure, so paint keeps its colour and
// the tank's shape reads (lit top/left, shaded right side, shadows under the gun, turret and fenders).
float exposure = 0.72;
float environmentIntensity = 0.22;
float environmentSpecularIntensity = 1.25;
float directLightIntensity = 1.0;

float3 envSkyColor     = float3(0.70, 0.75, 0.84);
float3 envHorizonColor = float3(0.80, 0.80, 0.80);
float3 envGroundColor  = float3(0.05, 0.045, 0.04);
float3 envSoftboxColor = float3(2.00, 1.90, 1.80);

// light travel directions (world space, Y up; the camera looks along +Z)
float3 pbrKeyDir   = float3(0.8, -0.9, 0.45);     // from the upper left, a little from the camera side
float3 pbrKeyColor = float3(6.0, 5.8, 5.4);
float3 pbrSideDir   = float3(1.0, -0.5, 0.2);
float3 pbrSideColor = float3(0.35, 0.36, 0.40);
float3 pbrFillDir   = float3(-0.5, 0.1, 0.0);
float3 pbrFillColor = float3(0.08, 0.10, 0.12);
float3 pbrFrontDir   = float3(0.05, 0.0, 0.5);
float3 pbrFrontColor = float3(0.15, 0.15, 0.16);

// ---- key-light shadows: depth map rendered from the key light (orthographic) ----
bool useShadows = false;
float4x4 lightViewProj;
float shadowTexel = 1.0 / 2048.0;

sampler2D shadowSampler : register(S6) =
	sampler_state
{
	MAGFILTER = POINT;
	MINFILTER = POINT;
	MIPFILTER = NONE;
	AddressU = Clamp;
	AddressV = Clamp;
};

const float2 shadowTaps[12] =
{
	float2(-0.94, -0.40), float2(0.95, -0.77), float2(-0.09, -0.93), float2(0.34, 0.29),
	float2(-0.92, 0.46), float2(-0.38, 0.86), float2(0.44, -0.29), float2(0.53, 0.76),
	float2(-0.38, -0.12), float2(0.97, 0.27), float2(0.18, -0.48), float2(-0.11, 0.30)
};

// 1 = lit by the key light, 0 = in its shadow; 12-tap PCF for soft edges
float KeyLightShadow(float3 position, float3 N)
{
	if (!useShadows)
		return 1.0;
	float4 lp = mul(float4(position, 1.0), lightViewProj);
	float2 uv = lp.xy / lp.w * float2(0.5, -0.5) + 0.5 + 0.5 * shadowTexel;
	if (uv.x <= 0.0 || uv.y <= 0.0 || uv.x >= 1.0 || uv.y >= 1.0)
		return 1.0;
	float depth = lp.z / lp.w;
	float NoL = saturate(dot(N, -normalize(pbrKeyDir)));
	float bias = 0.0008 + 0.0025 * (1.0 - NoL);
	float lit = 0.0;
	[loop]
	for (int i = 0; i < 12; ++i)
	{
		float stored = tex2Dlod(shadowSampler, float4(uv + shadowTaps[i] * 1.6 * shadowTexel, 0, 0)).r;
		lit += (depth - bias <= stored) ? 1.0 : 0.0;
	}
	return lit / 12.0;
}

float3 EnvironmentRadiance(float3 dir)
{
	float y = dir.y;
	float3 c;
	if (y >= 0)
		c = lerp(envHorizonColor, envSkyColor, pow(saturate(y), 0.6));
	else
		c = lerp(envHorizonColor, envGroundColor, pow(saturate(-y), 0.4));

	// a wide overhead softbox and two side panels give metal something to reflect
	float softbox = saturate(1.0 - abs(y - 0.6) * 5.0) * saturate(1.0 - abs(dir.x) * 1.2);
	float panels  = pow(saturate(abs(dir.x)), 6.0) * saturate(1.0 - abs(y) * 2.0);
	c += envSoftboxColor * (softbox + 0.45 * panels);
	return c * environmentIntensity;
}

float3 EnvironmentIrradiance(float3 n)
{
	// cosine-weighted average of the environment, approximated as a sky/ground hemisphere blend
	float3 up   = envSkyColor * 0.8 + envHorizonColor * 0.4 + envSoftboxColor * 0.18;
	float3 down = envGroundColor * 0.9 + envHorizonColor * 0.25;
	return lerp(down, up, saturate(0.5 + 0.5 * n.y)) * environmentIntensity;
}

// Karis' analytic approximation of the pre-integrated split-sum environment BRDF
float3 EnvironmentBrdf(float3 f0, float roughness, float NoV)
{
	const float4 c0 = float4(-1.0, -0.0275, -0.572, 0.022);
	const float4 c1 = float4(1.0, 0.0425, 1.04, -0.04);
	float4 r = roughness * c0 + c1;
	float a004 = min(r.x * r.x, exp2(-9.28 * NoV)) * r.x + r.y;
	float2 ab = float2(-1.04, 1.04) * a004 + r.zw;
	return f0 * ab.x + ab.y;
}

float3 DirectLight(float3 travelDir, float3 radiance, float3 N, float3 V, float3 albedo, float metallic,
                   float roughness, float3 f0)
{
	float3 L = normalize(-travelDir);
	float NoL = saturate(dot(N, L));

	float3 H = normalize(V + L);
	float NoV = max(dot(N, V), 0.001);
	float NoH = saturate(dot(N, H));
	float VoH = saturate(dot(V, H));

	float a = max(roughness * roughness, 0.002);
	float a2 = a * a;
	float d = NoH * NoH * (a2 - 1.0) + 1.0;
	float D = a2 / (PI * d * d);

	float k = (roughness + 1.0) * (roughness + 1.0) / 8.0;
	float G = (NoV / (NoV * (1.0 - k) + k)) * (NoL / (NoL * (1.0 - k) + k));

	float3 F = f0 + (1.0 - f0) * pow(1.0 - VoH, 5.0);

	float3 specular = D * G * F / (4.0 * NoV * NoL + 0.0001);
	float3 diffuse = (1.0 - F) * (1.0 - metallic) * albedo / PI;
	return (diffuse + specular) * radiance * NoL;
}

float3 ToneMap(float3 x)
{
	x *= exposure;
	// ACES filmic fit (Narkowicz)
	x = saturate((x * (2.51 * x + 0.03)) / (x * (2.43 * x + 0.59) + 0.14));
	return pow(x, 1.0 / 2.2);
}

float ScreenSpaceAmbientOcclusion(float2 uv, float3 position, float3 normal)
{
	float2 theta = normalize(tex2Dlod(randomSampler, float4(uv * 8, 0, 0)).xy * 2.0f - 1.0f);
	float rad = g_sample_rad / length(position - cameraPosition);
	float2x2 rot = float2x2(theta.x, theta.y, -theta.y, theta.x);
	float ao = 0;
	[loop]
	for (int j = 0; j < 32; ++j)
	{
		float2 offset = mul(rot, g_halton[j]) * rad;
		float3 diff = tex2Dlod(positionSampler, float4(uv + offset, 0, 0)).xyz - position;
		float len = max(length(diff), 0.0001);
		ao += max(0.0, dot(normal, diff / len) - g_bias) * (1.0 / (1.0 + len * g_scale)) * g_intensity;
	}
	return ao * 0.03125;
}

PixelShaderOutput PixelShaderFunction(VertexShaderOutput input)
{
	PixelShaderOutput output = (PixelShaderOutput)0;

	float4 colorSample = tex2D(diffuseSampler, input.UV);
	float4 normalSample = tex2D(normalSampler, input.UV);
	float4 positionSample = tex2D(positionSampler, input.UV);

	float3 albedo = colorSample.rgb;
	float gloss = colorSample.a;
	float3 N = normalize(normalSample.rgb);
	float metallic = saturate(normalSample.a);
	float3 position = positionSample.rgb;
	float ao = saturate(positionSample.a);

	float3 V = normalize(cameraPosition - position);
	// back faces seen through gaps would be lit from behind; flip them toward the viewer
	if (dot(N, V) < 0)
		N = -N;

	float roughness = clamp(1.0 - gloss, 0.04, 1.0);
	float3 f0 = lerp(float3(0.04, 0.04, 0.04), albedo, metallic);
	float NoV = max(dot(N, V), 0.001);

	float keyShadow = KeyLightShadow(position, N);

	float3 direct = 0;
	direct += DirectLight(pbrKeyDir, pbrKeyColor, N, V, albedo, metallic, roughness, f0) * keyShadow;
	direct += DirectLight(pbrSideDir, pbrSideColor, N, V, albedo, metallic, roughness, f0);
	direct += DirectLight(pbrFillDir, pbrFillColor, N, V, albedo, metallic, roughness, f0);
	direct += DirectLight(pbrFrontDir, pbrFrontColor, N, V, albedo, metallic, roughness, f0);
	direct *= directLightIntensity;

	float3 R = reflect(-V, N);
	float3 specularEnv = lerp(EnvironmentRadiance(R), EnvironmentIrradiance(R), saturate(roughness * roughness * 1.3));
	float3 envBrdf = EnvironmentBrdf(f0, roughness, NoV);
	float3 ambientSpecular = specularEnv * envBrdf * environmentSpecularIntensity;
	float3 ambientDiffuse = EnvironmentIrradiance(N) * albedo * (1.0 - metallic) * (1.0 - envBrdf);

	float occlusion = ao;
	if (useSSAO)
		occlusion *= saturate(1.0 - 1.5 * ScreenSpaceAmbientOcclusion(input.UV, position, N));

	// places the key light can't reach (under the gun, turret overhang, fenders) also see less of the sky
	float ambientShadow = lerp(0.55, 1.0, keyShadow);

	float3 color = direct * lerp(1.0, occlusion, 0.5) + (ambientDiffuse + ambientSpecular) * occlusion * ambientShadow;

	output.Color.rgb = ToneMap(color);
	output.Color.a = 1;
	return output;
}



float tankThickestArmor;
float tankThinnestArmor;     
float tankThickestSpacingArmor;
float tankThinnestSpacingArmor;

float regularArmorValueSelectionMax;
float regularArmorValueSelectionMin;

float spacingArmorValueSelectionMax;
float spacingArmorValueSelectionMin;


bool hasRegularArmorHintValue;
bool hasSpacingArmorHintValue;

float regularArmorHintValue;
float spacingArmorHintValue;

float highLightValue;

bool useBlackEdge;



// ---- Live armor (tanks.gg-style): colour each plate by the chance that the selected shell penetrates it ----
bool liveArmor = false;
float livePenetration = 200;     // mm at the selected distance
float liveCaliber = 100;         // mm
float liveNormalization = 5;     // degrees (0 for HE/HEAT)
float liveRicochetAngle = 70;    // degrees (90 = never)
bool liveNormalizes = true;      // AP / APCR / APHE
float livePenRandom = 0.25;      // +-25% penetration RNG

float3 LiveChanceColor(float chance)
{
	const float3 red = float3(0.85, 0.06, 0.05);
	const float3 orange = float3(0.95, 0.45, 0.05);
	const float3 yellow = float3(0.95, 0.88, 0.08);
	const float3 lime = float3(0.55, 0.85, 0.10);
	const float3 green = float3(0.05, 0.72, 0.12);
	if(chance < 0.25) return lerp(red, orange, chance / 0.25);
	if(chance < 0.5) return lerp(orange, yellow, (chance - 0.25) / 0.25);
	if(chance < 0.75) return lerp(yellow, lime, (chance - 0.5) / 0.25);
	return lerp(lime, green, (chance - 0.75) / 0.25);
}

float3 LiveArmorColor(float armor, float3 viewVec, float3 normal)
{
	if(armor <= 0.0)
		return float3(0.0, 0.7, 1.0);

	float cosine = abs(dot(normalize(viewVec), normalize(normal)));
	float angle = degrees(acos(saturate(cosine)));

	float normalization = liveNormalization;
	bool overmatch3 = false;
	if(liveNormalizes)
	{
		if(liveCaliber >= armor * 3.0)
		{
			overmatch3 = true;
			normalization *= 1.4 * liveCaliber / armor;
		}
		else if(liveCaliber >= armor * 2.0)
		{
			normalization *= 1.4 * liveCaliber / armor;
		}
	}

	if(!overmatch3 && angle > liveRicochetAngle)
		return float3(0.92, 0.12, 0.85);   // ricochet

	float effectiveAngle = angle;
	if(liveNormalizes)
		effectiveAngle = max(angle - normalization, 0.0);

	float effective = armor / max(cos(radians(effectiveAngle)), 0.02);
	float low = livePenetration * (1.0 - livePenRandom);
	float high = livePenetration * (1.0 + livePenRandom);
	float chance = smoothstep(0.0, 1.0, saturate((high - effective) / max(high - low, 0.001)));
	return LiveChanceColor(chance);
}

float3 ArmorTone(float3 PackedArmor,float2 uv,float3 lookDirection,float3 normal,float3 viewVec)
{
	float3 outColor;
	float armor;
	if(PackedArmor.b == 0.5)
	{
		armor = PackedArmor.r;
		if(armor < 0.0)
		{
			outColor = float3(0.0,0.7,1.0);
		}
		else
		{
			float armorIndex = (1-saturate (( armor - tankThinnestArmor)  / ( tankThickestArmor - tankThinnestArmor))) * 0.5 ;
			outColor = tex1D(armorColorSampler,armorIndex);
		}
	}
	else if(PackedArmor.b < 0.5)
	{		
		armor = PackedArmor.r;
		if(liveArmor)
		{
			outColor = LiveArmorColor(armor, viewVec, normal);
		}
		else if(armor < regularArmorValueSelectionMin || armor > regularArmorValueSelectionMax)
		{
			outColor = 1;
		}
		else
		{
			float armorIndex = (1-saturate (( armor - tankThinnestArmor)  / ( tankThickestArmor - tankThinnestArmor))) * 0.5 ;
			outColor = tex1D(armorColorSampler,armorIndex);
		}

		if(hasRegularArmorHintValue && !liveArmor)
		{
			if( abs(armor - regularArmorHintValue) < 0.5 )
			{
				outColor += highLightValue;
			}
		}

		if(useBlackEdge)
		{
			float rad = 0.0005 / length(lookDirection);  

			const float2 vec[8] = {float2(1,0),float2(-1,0),float2(0,1),float2(0,-1),float2(0.707,0.707),float2(-0.707,-0.707),float2(-0.707,0.707),float2(0.707,-0.707)};  
			int iterations = 8;

			for (int j = 0; j < iterations; ++j)  
			{  
				float2 coord = vec[j]*rad;
					float3 packedNearArmor = tex2D(diffuseSampler,coord+uv);
					float nearArmor =  packedNearArmor.r;
				if( nearArmor != armor)
				{
					return 0.12f;
				}
			}   
		}
	}
	else
	{
		armor = PackedArmor.g;

		if(liveArmor)
		{
			outColor = float3(0.48, 0.48, 0.95);   // spaced armour / tracks
		}
		else if(armor < spacingArmorValueSelectionMin || armor > spacingArmorValueSelectionMax)
		{
			outColor = 1;
		}
		else
		{
			float spacingIndex = (1-saturate((armor - tankThinnestSpacingArmor)  / ( tankThickestSpacingArmor - tankThinnestSpacingArmor))) * 0.5 + 0.5;
			outColor = tex1D(armorColorSampler,spacingIndex);
		}

		if (hasSpacingArmorHintValue && !liveArmor)
		{
			if( abs(armor - spacingArmorHintValue) < 0.5 )
			{
				outColor += highLightValue;
			}
		}

		if(useBlackEdge)
		{
			float rad = 0.0005 / length(lookDirection);  

			const float2 vec[8] = {float2(1,0),float2(-1,0),float2(0,1),float2(0,-1),float2(0.707,0.707),float2(-0.707,-0.707),float2(-0.707,0.707),float2(0.707,-0.707)};  
			int iterations = 8;

			for (int j = 0; j < iterations; ++j)  
			{  
				float2 coord = vec[j]*rad;
					float3 packedNearSpacingArmor = tex2D(diffuseSampler,coord+uv);
					float nearArmor = packedNearSpacingArmor.g;
				if( nearArmor != armor)
				{
					return 0.12f;
				}
			}   
		}
	}

	return  outColor;
}

PixelShaderOutput ArmorTonePixelShaderFunction(VertexShaderOutput input)
{
	PixelShaderOutput output = (PixelShaderOutput)0;	
	float3 specular;
	float4 outfloat;

	outfloat = tex2D(positionSampler,input.UV);
	float3 position = outfloat.rgb;
		specular.b = outfloat.a;

	outfloat = tex2D(normalSampler,input.UV);
	float3 normal = outfloat.rgb;
		specular.g = outfloat.a;
	float lookDirection = length(position-cameraPosition);
	outfloat = tex2D(diffuseSampler,input.UV);
	float3 diffuse = 0.8*ArmorTone(outfloat.rgb,input.UV,lookDirection,normal,position-cameraPosition); // 装甲模型色彩转换～
		specular.r = outfloat.a;
	Lighting mainLighting = GetDirectionalLight(mainLight,position-cameraPosition,normal);
	Lighting sideLighting = GetDirectionalLight(sideLight,position-cameraPosition,normal);
	Lighting highLighting = GetDirectionalLight(highLight,position-cameraPosition,normal);
	Lighting fillLighting = GetDirectionalLight(fillLight,position-cameraPosition,normal);
	float3 main = mainLighting.Diffuse*diffuse+mainLighting.Specular*specular;
	float3 side = sideLighting.Diffuse*diffuse+sideLighting.Specular*specular;
	float3 high = highLighting.Diffuse*diffuse+highLighting.Specular*specular;
	float3 fill = fillLighting.Diffuse*diffuse+fillLighting.Specular*specular;
	float ao = 0.0f;  
	if(useSSAO)
	{
		float2 theta = getRandom(input.UV);
		float rad = g_sample_rad / length(position-cameraPosition);  
		float2x2 rot 	= float2x2(theta.x,theta.y,-theta.y,theta.x);

		for (int j = 0; j < g_haltonIterations; ++j)  
		{  		
			float2 coord1 = mul(rot,g_halton[j])*rad;
			ao += doAmbientOcclusion(input.UV,coord1, position, normal);  
		}   

		ao *= 0.05;
	}
	output.Color.a = 1;
	output.Color.rgb = diffuse + 0.25 * high - 1.1* ao;

	return output;
}


technique Technique1
{
	pass Pass1
	{	
		VertexShader = compile vs_3_0 VertexShaderFunction();
		PixelShader = compile ps_3_0 PixelShaderFunction();

		ZEnable = false;
		StencilEnable = true;
		StencilPass = KEEP;
		StencilFunc = EQUAL;
		StencilRef = 1;
	}
}

technique Technique2
{
	pass Pass1
	{	
		VertexShader = compile vs_3_0 VertexShaderFunction();
		PixelShader = compile ps_3_0 ArmorTonePixelShaderFunction();

		ZEnable = false;
		StencilEnable = true;
		StencilPass = KEEP;
		StencilFunc = EQUAL;
		StencilRef = 1;
	}
}