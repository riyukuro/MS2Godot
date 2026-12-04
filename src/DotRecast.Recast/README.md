# DotRecast.Recast

Recast from [DotRecast](https://github.com/ikpil/DotRecast) 2024.2.3 (tag `2024.2.3`), under its license in
`LICENSE.txt`: the navmesh build step of the field navigation (`src/Ms2.Navigation`). It is built from source here so
that the build can keep its spans in arrays; DotRecast.Core and DotRecast.Detour stay the released packages. The
assembly keeps the release's name and version, so the navmesh caches stay valid while the output is the same.

Changes from the release, which leave the built navmesh byte-equal (the navigation tests compare a saved navmesh with
the release's for a set of fields):

- none yet: the release's source as it is.

A change that alters the built navmesh must raise `NavConfig.Version`, so the caches already built are built again.
