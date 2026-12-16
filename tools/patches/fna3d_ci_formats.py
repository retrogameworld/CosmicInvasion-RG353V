#!/usr/bin/env python3
# CI-RG353V texture carriers (only with CI_TEXFORMATS=1 and ASTC LDR support):
#  - SurfaceFormat.Dxt5 data is ASTC 4x4 blocks (same 16 bytes per 4x4 block) -> GL ASTC 4x4.
#  - SurfaceFormat.Dxt1 data is ETC2 RGB8 punch-through alpha (8 bytes per block) -> GL ETC2 RGB8A1.
#  - SurfaceFormat.Dxt3 data is one byte per pixel (palette index), rows padded to a multiple
#    of 4 pixels -> GL_R8, swizzle (R,R,R,1). The game's palette shaders read only .r.
# FNA is told S3TC/DXT1 are supported so it passes these through untouched.
# The converter (scripts/convert_textures.py) writes the game's textures in these carriers.
import sys
p = sys.argv[1] + '/src/FNA3D_Driver_OpenGL.c'
s = open(p).read()
if 'ciFormats' in s:
    print('already patched'); sys.exit(0)

a = 'static OpenGLRenderer *pumpRenderer = NULL; /* CI-RG353V */\n'
assert a in s
s = s.replace(a, a + '''static int ciFormats = 0; /* CI-RG353V texture carriers */
static GLenum ciInternalFormat(FNA3D_SurfaceFormat f)
{
	if (ciFormats && f == FNA3D_SURFACEFORMAT_DXT5) return 0x93B0; /* GL_COMPRESSED_RGBA_ASTC_4x4_KHR */
	if (ciFormats && f == FNA3D_SURFACEFORMAT_DXT1) return 0x9276; /* GL_COMPRESSED_RGB8_PUNCHTHROUGH_ALPHA1_ETC2 */
	return XNAToGL_TextureInternalFormat[f];
}
''', 1)

# device creation: enable
a = '\tpumpRenderer = renderer; /* CI-RG353V */\n'
assert a in s
s = s.replace(a, a + '''	if (SDL_getenv("CI_TEXFORMATS") != NULL && SDL_GL_ExtensionSupported("GL_KHR_texture_compression_astc_ldr"))
	{
		ciFormats = 1;
		renderer->supports_s3tc = 1;
		renderer->supports_dxt1 = 1;
		FNA3D_LogInfo("CI-RG353V: ASTC/ETC2/R8 texture carriers on");
	}
''', 1)

# CreateTexture2D
i = s.index('static FNA3D_Texture* OPENGL_CreateTexture2D(')
a = '\tglInternalFormat = XNAToGL_TextureInternalFormat[format];\n'
j = s.index(a, i)
s = s[:j] + '''\tglInternalFormat = ciInternalFormat(format);
	if (ciFormats && format == FNA3D_SURFACEFORMAT_DXT3)
	{
		for (i = 0; i < levelCount; i += 1)
		{
			renderer->glTexImage2D(GL_TEXTURE_2D, i, 0x8229 /* GL_R8 */,
				SDL_max(width >> i, 1), SDL_max(height >> i, 1), 0,
				0x1903 /* GL_RED */, GL_UNSIGNED_BYTE, NULL);
		}
		renderer->glTexParameteri(GL_TEXTURE_2D, 0x8E43 /* SWIZZLE_G */, 0x1903);
		renderer->glTexParameteri(GL_TEXTURE_2D, 0x8E44 /* SWIZZLE_B */, 0x1903);
		renderer->glTexParameteri(GL_TEXTURE_2D, 0x8E45 /* SWIZZLE_A */, 1 /* GL_ONE */);
		return (FNA3D_Texture*) result;
	}
''' + s[j + len(a):]

# SetTextureData2D
i = s.index('static void OPENGL_SetTextureData2D(')
a = '\tBindTexture(renderer, glTexture);\n\n\tglFormat = XNAToGL_TextureFormat[glTexture->format];\n'
j = s.index(a, i)
s = s[:j] + '''\tBindTexture(renderer, glTexture);

	if (ciFormats && glTexture->format == FNA3D_SURFACEFORMAT_DXT3)
	{
		renderer->glPixelStorei(GL_UNPACK_ALIGNMENT, 1);
		renderer->glPixelStorei(0x0CF2 /* GL_UNPACK_ROW_LENGTH */, (w + 3) & ~3);
		renderer->glTexSubImage2D(GL_TEXTURE_2D, level, x, y, w, h,
			0x1903 /* GL_RED */, GL_UNSIGNED_BYTE, data);
		renderer->glPixelStorei(0x0CF2, 0);
		renderer->glPixelStorei(GL_UNPACK_ALIGNMENT, 4);
		return;
	}

	glFormat = XNAToGL_TextureFormat[glTexture->format];
''' + s[j + len(a):]
k = s.index('\t\t\tXNAToGL_TextureInternalFormat[glTexture->format],\n', j)
s = s[:k] + '\t\t\tciInternalFormat(glTexture->format),\n' + s[k + len('\t\t\tXNAToGL_TextureInternalFormat[glTexture->format],\n'):]
open(p, 'w').write(s)
print('patched')
