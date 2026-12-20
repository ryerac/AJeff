# Icon packs

AJeff's Icon Library shows two kinds of pack:

- **Bundled packs** (JeffDock Core and Elgato Icons) are compiled into
  `AJeff.exe`.
- **Imported packs** are added by the user from `.jeffpack` files.

## Importing a pack

1. Select a button and open the **Icon Library**.
2. Choose **Import pack…** and pick a `.jeffpack` file.

The pack is selected in the **Pack** list straight away and stays available
after a restart. Importing a pack with the same id as one already imported
replaces it, which is how packs are updated.

Icons already assigned to buttons are not affected by updating or deleting a
pack: AJeff copies an icon into its own icon store when it is assigned.

## Where imported packs are stored

```text
%APPDATA%\JeffDock\IconPacks\<pack id>
```

To remove a pack, close AJeff and delete its directory. A pack can also be
installed by hand by unzipping it into a directory there.

## The `.jeffpack` format

A `.jeffpack` is a zip archive with a `pack.json` at its top level and one
directory per category:

```text
pack.json
lights/high-beam_on.png
lights/high-beam_off.png
radio/next.png
```

`pack.json` needs an `id` and should have a `name`:

```json
{
  "id": "truck-sim",
  "name": "Truck Sim (ETS2 / ATS)",
  "version": "1.0.0"
}
```

- `id` uses lowercase letters, digits, and hyphens. It names the pack's
  directory and prefixes every icon ID, so keep it stable between versions. It
  cannot be the id of a bundled pack (`core`, `elgato`).
- `name` is shown in the **Pack** list. Other fields are ignored.
- Icons are PNG, JPEG, or SVG files inside category directories; nested
  directories become nested categories. Use square images, ideally 256 pixels
  or larger.
- An SVG that uses `currentColor` can be recoloured in the Icon Library.
- Other `.json`, `.txt`, and `.md` files at the top level, such as a licence,
  are kept. Everything else in the archive is ignored.

Icon IDs follow the same rule as bundled packs:
`<pack id>/<category>/<filename without extension>`.

The [Truck Sim icon pack](https://github.com/ryerac/ajeff-ETS2-IconPack) is a
working example, including a build script that produces the archive.
