# Card art prompts (ChatGPT image generation, one chat for all sheets)

Every sheet: square 1024 x 1024, a 4 x 4 grid of square pictures separated by thin pure-black gutters, cells
listed left to right, top to bottom. Covers: 1536 x 1024, 3 x 2 grid. `tools/build_card_art.py` cuts them.

Shared style line (sent once at the start of the chat, then "same style" for every sheet):

> Collectible trading-card illustrations for a co-op horror-comedy game about scavenging loot in creepy places.
> Style: chunky stylised 3D render, slightly low-poly, soft volumetric lighting, saturated accent colours on dark
> moody backgrounds, a little goofy and a little creepy. One centred subject per cell, full figure visible, plain
> dark atmospheric backdrop. Absolutely no text, letters, numbers, logos, frames or borders inside the pictures.

## monsters_a (cards 1-16)
Gnome, Apex Predator, Shadow Child, Bowtie, Banger, Peeper, Spewer, Rugrat, Animal, Birthday Boy, Tick, Elsa,
Mentalist, Upscream, Chef, Bella.
## monsters_b (cards 17-29, last three cells black)
Oogly, Gambit, Heart Hugger, Cleanup Crew, Snatcher, Huntsman, Clown, Robe, Trudge, Headman, Loom, Reaper, Headgrab.
## riches
Gold ingot, plush corgi, whiskey bottle, graphics card, robot vacuum, RGB keyboard, crystal skull, maneki-neko,
centrifuge, antique cannon, iron bomb, quantum computer, living portrait, crystal coffin, golden egg, eternal sun.
## extractors (last four cells black)
Extraction platform in a manor, arctic lab, wizard academy, museum, desert resort, fairy-tale realm; overloaded,
tax return money bag, broken and sparking, pumpkin tower, last call red alarm, golden extractor.
## pets
The courier animals in menu order: penguin, chicken, cat, owl, beaver, sheep, cow, dog, fairy, little devil,
little angel, dragon, little mermaid, skeleton, elemental, phoenix.
## upgrades
Upgrade canisters: health, stamina, strength, sprint speed, grab range, extra jump, crouch rest, tumble launch,
map player count, armor, inventory slot, tumble wings, health regen, autoscan, death head battery, death protection.
## covers (3 x 2, last cell black)
Pack covers: monsters, riches, extractors, pets, upgrades.
