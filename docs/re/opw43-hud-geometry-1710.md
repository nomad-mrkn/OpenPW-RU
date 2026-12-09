# OPW-43 HUD geometry

The owner approved the v0.5 piece-and-tile proportions from `f4d772131b3702767551c07742dd80b5a3331c19` on the OpenPW-RU `a30fa3082c0a70a3f91a0f2f0e4970c5971100fe` base. The retained stock P01 frame is 800×600 with a 161-pixel Primitive bar. At 1280×720 the restored bar uses native size. At 1920×1080 it scales every piece by 226.8/161. The four race atlases share the 800-pixel reference width and use their own art heights and bottom-aligned interaction regions.

The v0.5 draw loop distributed the available side width across a whole number of tile draws, which slightly changed their horizontal scale. The owner decision also explicitly calls for uniform scale and seamless repeats. Direct repeats exposed different colors at the two edges of the tile. Alternating reflection joins each repeated edge to itself. A reflected pair of clipped tiles absorbs the fractional remainder and leaves the source edges that meet the fixed and join pieces in their original orientation.

The center stays whole and centered. Its 112×112 native aperture sets the minimap bounds. The Menu, Allies and Messages widgets use each race's existing plaque coordinates. The command grid keeps its native width beside the radar, and the compact selection header leaves room for the level badge and HP and mana tracks. The existing P01 notice and minimap order paths are exercised in the running game.

`Opw40Hud`'s optional placement assertions were recorded against the later cropped bar. They pin shelf and raised heights to 17% and 25% of the viewport, and keep the command dock near the far right. The restored Primitive shelf and center are 105 and 161 pixels at 1280×720, and 148 and 227 pixels at 1920×1080. Those approved sizes conflict with the pinned heights. The retained placement run reached the height assertion at both sizes. The behavior-only invocation passed and the existing assertions are preserved.

The lane receipt at `.runtime/opw43-hud-geometry-1710/receipt.json` records the paired captures, the live probe and selector replay, and the exact commands and digests for coordinator replay. Raw frames and converted art stay in local runtime storage.
