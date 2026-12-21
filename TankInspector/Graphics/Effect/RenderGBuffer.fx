float4x4 viewProj;
float4x4 world;

bool useDiffuse = false;
bool useNormal = false;
bool useSpecular = false;
bool useArmor = false;
bool spacingArmor = false;
bool useNormalPackDXT1 = false;
bool useMetallicDetail = false;
bool useNormalBC1 = true;

// PBR (WoT "PBS" materials): metallicGlossMap = R gloss, G metallic; excludeMaskAndAOMap G = ambient occlusion
bool usePBS = false;
bool useAOMap = false;
float detailPowerGloss = 0.35;
// Details_map (WoT's shared micro-detail texture, tiled ~7x over the part): R = fine scratches/height (gloss and
// albedo variation), G/B = a cast-steel grain normal map; it gives the armour its surface texture up close
float detailPowerAlbedo = 0.11;
float detailNormalStrength = 0.35;

// 2D camouflage (customization camouflages): pattern texture whose RGBA channels weight 4 palette colours,
// tiled over the part's UV, kept off excluded areas by excludeMaskAndAOMap.r
bool useCamouflage = false;
float4 camoTiling = {1.0f, 1.0f, 0.0f, 0.0f};   // u scale, v scale, u offset, v offset
float camoRotation = 0.0f;
float4 camoColor0;                               // linear rgb, a = coverage
float4 camoColor1;
float4 camoColor2;
float4 camoColor3;

int maxAnisotropy = 16;
float armorValue;
float armorChanceToHitByProjectile;

bool alphaTestEnable = false;
float alphaReference;

float4 detailUVTiling;
float detailPower;

float4 diffuseColor = {1.0f, 1.0f, 1.0f, 1.0f};
float4 specularColor = {0.1f, 0.1f, 0.1f, 1.0f};

sampler2D diffuseSampler : register(S0)=
	sampler_state
{
    MinFilter = ANISOTROPIC;
    MagFilter = ANISOTROPIC;
    MipFilter = ANISOTROPIC;
    MaxAnisotropy = maxAnisotropy;
	AddressU = Wrap;
    AddressV = Wrap;
};

sampler2D normalSampler : register(S1)=
	sampler_state
{
	MAGFILTER = ANISOTROPIC;
    MINFILTER = ANISOTROPIC;
    MIPFILTER = ANISOTROPIC;
	MaxAnisotropy = maxAnisotropy;
    AddressU = Wrap;
    AddressV = Wrap;
};

sampler2D specularSampler : register(S2)=
	sampler_state
{
    MAGFILTER = ANISOTROPIC;
    MINFILTER = ANISOTROPIC;
    MIPFILTER = ANISOTROPIC;
	MaxAnisotropy = maxAnisotropy;
    AddressU = Wrap;
    AddressV = Wrap;
};

sampler2D metallicDetailSampler : register(S3)=
	sampler_state
{
    MAGFILTER = ANISOTROPIC;
    MINFILTER = ANISOTROPIC;
    MIPFILTER = ANISOTROPIC;
	MaxAnisotropy = maxAnisotropy;
    AddressU = Wrap;
    AddressV = Wrap;
};

sampler2D aoSampler : register(S4)=
	sampler_state
{
    MAGFILTER = LINEAR;
    MINFILTER = LINEAR;
    MIPFILTER = LINEAR;
    AddressU = Wrap;
    AddressV = Wrap;
};

sampler2D camoSampler : register(S5)=
	sampler_state
{
    MAGFILTER = LINEAR;
    MINFILTER = LINEAR;
    MIPFILTER = LINEAR;
    AddressU = Wrap;
    AddressV = Wrap;
};

// Paints the camouflage over a linear albedo. The base texture's own light/dark detail (dirt, edges, rivets) is
// kept by scaling the camo colour with the albedo relative to its blurred local average.
float3 ApplyCamouflage(float3 albedo, float2 uv)
{
	float excluded = tex2D(aoSampler, uv).r;
	float s = sin(camoRotation);
	float c = cos(camoRotation);
	float2 ruv = float2(uv.x * c - uv.y * s, uv.x * s + uv.y * c);
	float4 w = tex2D(camoSampler, ruv * camoTiling.xy + camoTiling.zw);

	float3 camo = camoColor0.rgb * w.r + camoColor1.rgb * w.g + camoColor2.rgb * w.b + camoColor3.rgb * w.a;
	float coverage = saturate(camoColor0.a * w.r + camoColor1.a * w.g + camoColor2.a * w.b + camoColor3.a * w.a);
	coverage *= saturate(1.0 - excluded);

	float3 average = pow(abs(tex2Dbias(diffuseSampler, float4(uv, 0, 6)).rgb), 2.2);
	float lum = dot(albedo, float3(0.3, 0.59, 0.11));
	float avgLum = max(dot(average, float3(0.3, 0.59, 0.11)), 0.02);
	// detail may darken (dirt, gaps) but only lift a little, otherwise light paints glow
	float detail = clamp(lum / avgLum, 0.35, 1.1);

	// palette colours are paint colours; keep them in a physically sensible albedo range (bright white paint
	// is ~0.55 linear) and a little below the raw palette, like the game's hangar
	camo *= 0.95;
	float peak = max(max(camo.r, camo.g), camo.b);
	camo *= min(1.0, 0.6 / max(peak, 0.0001));

	return lerp(albedo, camo * detail, coverage);
}

struct VS_IN
{
	float4 pos : POSITION0;
	float3 normal : NORMAL0;
	float2 uv: TEXCOORD0;
	float3 tangent : TANGENT0;
	float3 binormal : BINORMAL0;
};

struct TRACER_VS_IN
{
	float4 pos : POSITION0;
	float color : COLOR0;
};

struct PS_IN
{
    float4 pos : POSITION0;
    float2 uv  : TEXCOORD0;
    float3 normal : TEXCOORD1;
    float3 pointPosition : TEXCOORD2;
	float3x3 tangentToWorld : TEXCOORD3;
};

struct TRACER_PS_IN
{
	float4 pos : POSITION0;
	float color : COLOR0;
	float3 pointPosition : TEXCOORD0;
};

struct PS_OUT
{
    half4 color : COLOR0;
    half4 normal : COLOR1;
    half4 position : COLOR2;
};


TRACER_PS_IN TracerVertexShaderFunction(TRACER_VS_IN input)
{
	TRACER_PS_IN output = (TRACER_PS_IN)0;
	float4 worldPosition = mul(input.pos, world);
    output.pos = mul(worldPosition, viewProj);
	output.pointPosition = worldPosition;
	output.color = input.color;
	return output;
}



PS_OUT TracerPixelShaderFunction(TRACER_PS_IN input)
{
	PS_OUT output = (PS_OUT)0;

	float3 color;
	color.r = input.color;
	color.g = 0;

	if(useArmor)
	{
		color.b = 0.5;
	}
	else
	{
		color = 0.5;
	}


	float3 specular = 0.0;

	output.color.rgb = color;
	output.color.a = specular.r;

	float3 normal = float3(0,0,-1);

	normal = normalize(normal);
	output.normal.rgb = normal;
	output.normal.a = specular.g;

	output.position.rgb  = input.pointPosition;                  
	output.position.a = 1.0;

    return output;
}

PS_IN VertexShaderFunction(VS_IN input)
{
    PS_IN output = (PS_IN)0;

    float4 worldPosition = mul(input.pos, world);
    output.pos = mul(worldPosition, viewProj);

    output.uv = input.uv;

	output.normal = mul(input.normal,world);

	output.pointPosition = worldPosition;

	if(useNormal)
	{
		float3x3 tangentToObject;
		tangentToObject[0] = input.tangent;
		tangentToObject[1] = input.binormal;
		tangentToObject[2] = input.normal;

		output.tangentToWorld = mul(tangentToObject, world);
	}

    return output;
}

PS_OUT PixelShaderFunction(PS_IN input)
{
    PS_OUT output = (PS_OUT)0;

	// G-buffer layout (PBR):
	//   COLOR0 rgb = albedo in linear space (armour mode: packed armour values), a = gloss
	//   COLOR1 rgb = world normal,                                              a = metallic
	//   COLOR2 rgb = world position,                                            a = ambient occlusion
	float3 color = 0;
	bool armorMode = false;

	float4 detailSample = float4(0.5, 0.5, 0.5, 0.0);
	if(useMetallicDetail && !useArmor)
		detailSample = tex2D(metallicDetailSampler, input.uv * detailUVTiling.xy);
	float2 detailNormal = (detailSample.gb * 2.0 - 1.0) * detailNormalStrength * (useMetallicDetail && !useArmor ? 1.0 : 0.0);

	if(useDiffuse)
	{
		float4 albedoSample = tex2D(diffuseSampler,input.uv);
		if( alphaTestEnable && albedoSample.a < alphaReference )
			discard;

		// textures are sRGB-encoded; light in linear space
		color = pow(abs(albedoSample.rgb), 2.2);

		if(useCamouflage && useAOMap)
			color = ApplyCamouflage(color, input.uv);
	}
	else if(useArmor)
	{
		armorMode = true;
		if(spacingArmor)
		{
			color.g = armorValue;
			color.r = 0;
		}
		else
		{
			color.r = armorValue;
			color.g = 0;
		}
		color.b = spacingArmor ? 1.0 : 0.0;
	}
	else
	{
		color = pow(abs(diffuseColor.rgb), 2.2);
	}

	float gloss = 0.3;
	float metallic = 0.0;
	if(useSpecular)
	{
		float4 specularSample = tex2D(specularSampler, input.uv);
		if(usePBS)
		{
			gloss = specularSample.r;
			// metalness is stored with the sRGB curve: ~0.24 on painted armour is really ~0.05
			metallic = pow(abs(specularSample.g), 2.2);
		}
		else
		{
			// legacy specular map: treat brightness as glossiness of a painted (non-metal) surface
			gloss = saturate(dot(specularSample.rgb, float3(0.333, 0.333, 0.333)) * 1.2);
		}
	}

	if(useMetallicDetail && !armorMode)
	{
		gloss = saturate(gloss + (detailSample.r - 0.5) * detailPowerGloss);
		color *= 1.0 + (detailSample.r - 0.5) * 2.0 * detailPowerAlbedo;
	}

	float ao = 1.0;
	if(useAOMap)
		ao = tex2D(aoSampler, input.uv).g;

	if(armorMode)
	{
		gloss = 0;
		metallic = 0;
		ao = 1;
	}

	output.color.rgb = color;
	output.color.a = gloss;

	float3 normal;
	if(useNormal)
    {
		float3 normalMap;
		if(useNormalBC1)
		{
			float4 normalPackMap = tex2D(normalSampler, input.uv);
			normalPackMap = 2.0f * normalPackMap - 1.0f;
			normalMap = float3(normalPackMap.r + detailNormal.x, normalPackMap.g + detailNormal.y, normalPackMap.b);
		}
		else
		{
			float4 normalPackMap = tex2D(normalSampler, input.uv);
			if (alphaTestEnable && normalPackMap.r < alphaReference)
				discard;
			normalPackMap = 2.0f * normalPackMap - 1.0f;
			float2 nxy = float2(normalPackMap.a, normalPackMap.g);
			normalMap = float3(nxy + detailNormal, sqrt(saturate(1 - dot(nxy, nxy))));
		}

		normal = normalize(mul(normalMap, input.tangentToWorld));
	}
	else
		normal = input.normal;

	normal = normalize(normal);
	output.normal.rgb = normal;
	output.normal.a = metallic;

	output.position.rgb  = input.pointPosition;
	output.position.a = ao;

    return output;
}


technique Technique1
{
    pass Pass0
    {
        VertexShader = compile vs_3_0 VertexShaderFunction();
        PixelShader = compile ps_3_0 PixelShaderFunction();

		ZEnable = true;        
        StencilEnable = true;
        StencilPass = REPLACE;
        StencilRef = 1;
    }

	pass Pass1
    {
        VertexShader = compile vs_3_0 TracerVertexShaderFunction();
        PixelShader = compile ps_3_0 TracerPixelShaderFunction();

		ZEnable = true;  
        StencilEnable = true;
        StencilPass = REPLACE;
        StencilRef = 1;
    }
}


// ---- key-light shadow map: depth of the tank seen from the light (orthographic, so depth is linear) ----
struct SHADOW_PS_IN
{
	float4 pos : POSITION0;
	float2 uv : TEXCOORD0;
	float depth : TEXCOORD1;
};

SHADOW_PS_IN ShadowVertexShaderFunction(VS_IN input)
{
	SHADOW_PS_IN output = (SHADOW_PS_IN)0;
	output.pos = mul(mul(input.pos, world), viewProj);
	output.depth = output.pos.z / output.pos.w;
	output.uv = input.uv;
	return output;
}

float4 ShadowPixelShaderFunction(SHADOW_PS_IN input) : COLOR0
{
	// see-through parts (track links, nets) must not cast solid shadows
	if (alphaTestEnable && useDiffuse && tex2D(diffuseSampler, input.uv).a < alphaReference)
		discard;
	return float4(input.depth, 0, 0, 1);
}

technique ShadowDepth
{
	pass Pass0
	{
		VertexShader = compile vs_3_0 ShadowVertexShaderFunction();
		PixelShader = compile ps_3_0 ShadowPixelShaderFunction();
	}
}
