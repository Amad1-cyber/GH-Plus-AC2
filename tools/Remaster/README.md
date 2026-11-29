# Remaster grade 1

Local 2x colour texture enhancement and a native in-game **Remastery** graphics option for the 2002 AC2 client. See
[DEVELOPMENT-CHECKLIST.md](../../DEVELOPMENT-CHECKLIST.md) for scope, commands and remaining graphics work.

`audit` reads the installation. `build` requires a new destination, copies the installation, then adds new 2x colour
surfaces and texture references through a fresh DAT B-tree. Bicubic enlargement, edge sharpening and contrast enhance the
existing art. Material normal/specular/data maps are protected. UI-only art, unsupported encodings and source surfaces
larger than 512 pixels are skipped. Native compression and transparent silhouettes are retained, and original lower mip
surfaces stay unchanged. Every original record is read back with `DatReader`.
`verify` checks archive hashes, 2x dimensions and texture order; supplying the original installation as an extra argument
also checks every unrelated record is unchanged and every generated record matches its manifest.
`audit-options` reads native option labels; `self-test` checks six supported texture formats and alpha silhouettes.

**Options > Client > Graphics Options > Remastery**, highest detail for Grade 1; lower settings use original levels.
This renames the existing native Texture Detail selector. Restart the client to reload cached scene textures if needed.

Use a new destination outside the installed game folder. The original installation is the rollback. Generated clients
contain the user's game assets and belong outside release/source packages. Newly painted art, shaders, replacement meshes
and climate simulation are remaining work; this tool enhances the existing textures. Real-client appearance and
performance require separate validation.
