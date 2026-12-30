namespace Osm2ValveMaps.Core;

/// <summary>Material slot for a generated point-prop box; exporters map it to their own palette.</summary>
internal enum PointPropSlot
{
	Wall,
	Roof,
	Ground,
	Ceiling,
	RailSteel
}

/// <summary>
/// One axis-aligned box of a point prop, positioned in the prop's local frame (X = along,
/// Z = across, or the opposite when <paramref name="Across"/> is true; Y = metres above ground).
/// </summary>
internal readonly record struct PointPropPart(
	double LocalX,
	double LocalZ,
	double BottomMeters,
	double SizeXMeters,
	double SizeZMeters,
	double HeightMeters,
	PointPropSlot Slot,
	bool Across = false)
{
	public bool IsHorizontal() => HeightMeters <= 0.25 && SizeXMeters > HeightMeters && SizeZMeters > HeightMeters;
}

/// <summary>
/// Builds the shared point props (cafes, shop signs, amenities, street furniture, man_made,
/// power, historic, emergency, advertising, tourism) once for all three exporters so .map, .vmf
/// and .obj agree on sizes and part counts. Other point kinds keep their own exporter cases.
/// </summary>
internal static class PointPropBuilder
{
	public static IReadOnlyList<PointPropPart> Build(OsmPointFeature point)
	{
		var parts = new List<PointPropPart>();
		switch (point.Kind)
		{
			case OsmPointKind.Cafe:
		{
			double tableTop = RealisticDimensions.CafeTableHeightMeters - RealisticDimensions.CafeTableTopThicknessMeters;
			double parasolBottom = RealisticDimensions.CafeParasolHeightMeters - RealisticDimensions.CafeParasolThicknessMeters;
			double seatBottom = RealisticDimensions.CafeChairSeatHeightMeters - RealisticDimensions.CafeChairSeatThicknessMeters;
			Add(parts, 0, 0, 0, RealisticDimensions.CafeTablePedestalSizeMeters, RealisticDimensions.CafeTablePedestalSizeMeters, tableTop, PointPropSlot.Wall);
			Add(parts, 0, 0, tableTop, RealisticDimensions.CafeTableSizeMeters, RealisticDimensions.CafeTableSizeMeters, RealisticDimensions.CafeTableTopThicknessMeters, PointPropSlot.Roof);
			Add(parts, 0, 0, RealisticDimensions.CafeTableHeightMeters, RealisticDimensions.CafePoleSizeMeters, RealisticDimensions.CafePoleSizeMeters, parasolBottom - RealisticDimensions.CafeTableHeightMeters, PointPropSlot.Wall);
			Add(parts, 0, 0, parasolBottom, RealisticDimensions.CafeParasolDiameterMeters, RealisticDimensions.CafeParasolDiameterMeters, RealisticDimensions.CafeParasolThicknessMeters, PointPropSlot.Roof);
			foreach (double side in new[] { -1.0, 1.0 })
			{
				double chairX = side * RealisticDimensions.CafeChairOffsetMeters;
				Add(parts, chairX, 0, 0, 0.1, 0.1, seatBottom, PointPropSlot.Wall);
				Add(parts, chairX, 0, seatBottom, RealisticDimensions.CafeChairSeatSizeMeters, RealisticDimensions.CafeChairSeatSizeMeters, RealisticDimensions.CafeChairSeatThicknessMeters, PointPropSlot.Roof);
				Add(parts, side * RealisticDimensions.CafeChairBackCenterMeters, 0, RealisticDimensions.CafeChairSeatHeightMeters, RealisticDimensions.CafeChairBackThicknessMeters, RealisticDimensions.CafeChairSeatSizeMeters, RealisticDimensions.CafeChairBackTopMeters - RealisticDimensions.CafeChairSeatHeightMeters, PointPropSlot.Roof);
			}
			break;
		}

		case OsmPointKind.ShopSign:
		{
			double plateTop = RealisticDimensions.ShopSignPlateBottomMeters + RealisticDimensions.ShopSignPlateHeightMeters;
			Add(parts, 0, 0, 0, RealisticDimensions.ShopSignBaseSizeMeters, RealisticDimensions.ShopSignBaseSizeMeters, RealisticDimensions.ShopSignBaseHeightMeters, PointPropSlot.Ground);
			Add(parts, 0, 0, RealisticDimensions.ShopSignBaseHeightMeters, RealisticDimensions.ShopSignPoleSizeMeters, RealisticDimensions.ShopSignPoleSizeMeters, RealisticDimensions.ShopSignPoleHeightMeters - RealisticDimensions.ShopSignBaseHeightMeters, PointPropSlot.Wall);
			Add(parts, RealisticDimensions.ShopSignArmLengthMeters * 0.5, 0, plateTop, RealisticDimensions.ShopSignArmLengthMeters, RealisticDimensions.ShopSignArmThicknessMeters, RealisticDimensions.ShopSignArmHeightMeters, PointPropSlot.Wall);
			Add(parts, RealisticDimensions.ShopSignPanelOffsetMeters, 0, RealisticDimensions.ShopSignPlateBottomMeters, RealisticDimensions.ShopSignPlateWidthMeters, RealisticDimensions.ShopSignPlateThicknessMeters, RealisticDimensions.ShopSignPlateHeightMeters, PointPropSlot.Roof);
			break;
		}

		case OsmPointKind.DrinkingWater:
				Add(parts, 0, 0, 0, RealisticDimensions.DrinkingWaterColumnSizeMeters, RealisticDimensions.DrinkingWaterColumnSizeMeters, RealisticDimensions.DrinkingWaterColumnHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, 0, 0.81, RealisticDimensions.DrinkingWaterBasinSizeMeters, RealisticDimensions.DrinkingWaterBasinSizeMeters, RealisticDimensions.DrinkingWaterBasinThicknessMeters, PointPropSlot.Roof);
				break;

			case OsmPointKind.VendingMachine:
				Add(parts, 0, 0, 0, RealisticDimensions.VendingMachineWidthMeters, RealisticDimensions.VendingMachineDepthMeters, RealisticDimensions.VendingMachineHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, -RealisticDimensions.VendingMachineDepthMeters * 0.5 - 0.025, 0.35, 0.75, 0.05, 1.3, PointPropSlot.Roof);
				break;

			case OsmPointKind.Atm:
				Add(parts, 0, 0, 0, RealisticDimensions.AtmWidthMeters, RealisticDimensions.AtmDepthMeters, RealisticDimensions.AtmHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, -RealisticDimensions.AtmDepthMeters * 0.5 - 0.025, 0.9, 0.5, 0.05, 0.5, PointPropSlot.Roof);
				break;

			case OsmPointKind.RecyclingContainer:
				Add(parts, 0, 0, 0, RealisticDimensions.RecyclingWidthMeters, RealisticDimensions.RecyclingDepthMeters, RealisticDimensions.RecyclingHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, 0, RealisticDimensions.RecyclingHeightMeters, RealisticDimensions.RecyclingWidthMeters + 0.06, RealisticDimensions.RecyclingDepthMeters + 0.06, 0.08, PointPropSlot.Roof);
				break;

			case OsmPointKind.BicycleParking:
			{
				double half = RealisticDimensions.BicycleRackLengthMeters * 0.5 - 0.05;
				foreach (double side in new[] { -half, half })
					Add(parts, side, 0, 0, 0.08, 0.08, RealisticDimensions.BicycleRackHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, 0, RealisticDimensions.BicycleRackHeightMeters - 0.1, RealisticDimensions.BicycleRackLengthMeters, 0.08, 0.08, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.Shelter:
			{
				double halfWidth = RealisticDimensions.ShelterWidthMeters * 0.5 - 0.15;
				double halfDepth = RealisticDimensions.ShelterDepthMeters * 0.5 - 0.15;
				Add(parts, 0, 0, 0, RealisticDimensions.ShelterWidthMeters, RealisticDimensions.ShelterDepthMeters, RealisticDimensions.ShelterFloorThicknessMeters, PointPropSlot.Ground);
				Add(parts, -halfWidth, -halfDepth, 0, 0.12, 0.12, RealisticDimensions.ShelterPostHeightMeters, PointPropSlot.Wall);
				Add(parts, halfWidth, -halfDepth, 0, 0.12, 0.12, RealisticDimensions.ShelterPostHeightMeters, PointPropSlot.Wall);
				Add(parts, -halfWidth, halfDepth, 0, 0.12, 0.12, RealisticDimensions.ShelterPostHeightMeters, PointPropSlot.Wall);
				Add(parts, halfWidth, halfDepth, 0, 0.12, 0.12, RealisticDimensions.ShelterPostHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, 0, RealisticDimensions.ShelterPostHeightMeters, RealisticDimensions.ShelterRoofWidthMeters, RealisticDimensions.ShelterRoofDepthMeters, RealisticDimensions.ShelterRoofThicknessMeters, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.Fountain:
				Add(parts, 0, 0, 0, RealisticDimensions.FountainBasinSizeMeters, RealisticDimensions.FountainBasinSizeMeters, RealisticDimensions.FountainRimHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, 0, RealisticDimensions.FountainRimHeightMeters, RealisticDimensions.FountainPedestalSizeMeters, RealisticDimensions.FountainPedestalSizeMeters, RealisticDimensions.FountainPedestalHeightMeters - RealisticDimensions.FountainRimHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, 0, RealisticDimensions.FountainPedestalHeightMeters, RealisticDimensions.FountainBowlSizeMeters, RealisticDimensions.FountainBowlSizeMeters, RealisticDimensions.FountainBowlThicknessMeters, PointPropSlot.Roof);
				break;

			case OsmPointKind.PicnicTable:
				Add(parts, 0, 0, RealisticDimensions.PicnicTableHeightMeters - RealisticDimensions.PicnicTableTopThicknessMeters, RealisticDimensions.PicnicTableLengthMeters, RealisticDimensions.PicnicTableWidthMeters, RealisticDimensions.PicnicTableTopThicknessMeters, PointPropSlot.Roof);
				foreach (double side in new[] { -RealisticDimensions.PicnicBenchOffsetMeters, RealisticDimensions.PicnicBenchOffsetMeters })
					Add(parts, 0, side, RealisticDimensions.PicnicBenchSeatHeightMeters - RealisticDimensions.PicnicTableTopThicknessMeters, RealisticDimensions.PicnicTableLengthMeters, RealisticDimensions.PicnicBenchSeatWidthMeters, RealisticDimensions.PicnicTableTopThicknessMeters, PointPropSlot.Roof);
				foreach (double side in new[] { -RealisticDimensions.PicnicTableLengthMeters * 0.5 + 0.15, RealisticDimensions.PicnicTableLengthMeters * 0.5 - 0.15 })
					Add(parts, side, 0, 0, 0.08, 1.3, RealisticDimensions.PicnicTableHeightMeters - RealisticDimensions.PicnicTableTopThicknessMeters, PointPropSlot.Wall);
				break;

			case OsmPointKind.Mast:
			{
				double h = Math.Max(2.0, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.MastDefaultHeightMeters));
				Add(parts, 0, 0, 0, 0.8, 0.8, 0.6, PointPropSlot.Wall);
				Add(parts, 0, 0, 0.6, 0.3, 0.3, h - 0.6, PointPropSlot.Wall);
				Add(parts, 0, 0, h - 0.25, 0.9, 0.14, 0.25, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.Chimney:
			{
				double h = Math.Max(3.0, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.ChimneyDefaultHeightMeters));
				Add(parts, 0, 0, 0, 0.9, 0.9, 2.0, PointPropSlot.Wall);
				Add(parts, 0, 0, 2.0, 0.55, 0.55, h - 2.0, PointPropSlot.Wall);
				Add(parts, 0, 0, h - 0.25, 0.75, 0.75, 0.25, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.WaterTower:
			{
				double h = Math.Max(4.0, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.WaterTowerDefaultHeightMeters));
				double stem = Math.Min(2.5, h * 0.4);
				double tankHeight = Math.Max(1.0, h - stem - 0.3);
				Add(parts, 0, 0, 0, 1.0, 1.0, stem, PointPropSlot.Wall);
				Add(parts, 0, 0, stem, 3.2, 3.2, tankHeight, PointPropSlot.Wall);
				Add(parts, 0, 0, stem + tankHeight, 3.5, 3.5, 0.3, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.Silo:
			{
				double h = Math.Max(2.0, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.SiloDefaultHeightMeters));
				Add(parts, 0, 0, 0, 3.0, 3.0, h - 0.8, PointPropSlot.Wall);
				Add(parts, 0, 0, h - 0.8, 2.6, 2.6, 0.8, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.StorageTank:
			{
				double h = Math.Max(1.5, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.StorageTankDefaultHeightMeters));
				Add(parts, 0, 0, 0, 3.2, 3.2, h - 0.2, PointPropSlot.Wall);
				Add(parts, 0, 0, h - 0.2, 3.3, 3.3, 0.2, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.WaterWell:
			{
				double h = Math.Max(1.5, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.WaterWellDefaultHeightMeters));
				double postTop = h - 0.12;
				Add(parts, 0, 0, 0, 1.2, 1.2, 0.8, PointPropSlot.Wall);
				foreach (double side in new[] { -0.5, 0.5 })
					Add(parts, side, 0, 0.8, 0.1, 0.1, postTop - 0.8, PointPropSlot.Wall);
				Add(parts, 0, 0, postTop, 1.6, 1.4, 0.12, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.Lighthouse:
			{
				double h = Math.Max(4.0, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.LighthouseDefaultHeightMeters));
				Add(parts, 0, 0, 0, 1.8, 1.8, 0.6, PointPropSlot.Wall);
				Add(parts, 0, 0, 0.6, 1.2, 1.2, h - 1.8, PointPropSlot.Wall);
				Add(parts, 0, 0, h - 1.2, 2.0, 2.0, 0.2, PointPropSlot.Roof);
				Add(parts, 0, 0, h - 1.0, 0.9, 0.9, 1.0, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.Crane:
			{
				double h = Math.Max(5.0, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.CraneDefaultHeightMeters));
				Add(parts, 0, 0, 0, 1.2, 1.2, h - 0.5, PointPropSlot.Wall);
				Add(parts, 4.0, 0, h - 0.5, 10.0, 0.4, 0.5, PointPropSlot.Roof);
				Add(parts, -1.0, 0, h - 0.9, 1.0, 0.8, 0.9, PointPropSlot.Wall);
				break;
			}
			case OsmPointKind.SummitCross:
			{
				double h = Math.Max(2.0, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.SummitCrossHeightMeters));
				Add(parts, 0, 0, 0, 0.9, 0.9, 0.35, PointPropSlot.Wall);
				Add(parts, 0, 0, 0.35, 0.18, 0.18, h - 0.35, PointPropSlot.Wall);
				Add(parts, 0, 0, Math.Max(0.6, h - 1.2), 1.4, 0.16, 0.16, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.PowerTower:
			{
				double h = Math.Max(8.0, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.PowerTowerDefaultHeightMeters));
				Add(parts, 0, 0, 0, 1.0, 1.0, 0.6, PointPropSlot.Wall);
				Add(parts, 0, 0, 0.6, 0.4, 0.4, h - 0.6, PointPropSlot.Wall);
				Add(parts, 0, 0, h - 0.8, 3.0, 0.16, 0.16, PointPropSlot.Roof);
				Add(parts, 0, 0, h - 2.0, 2.6, 0.16, 0.16, PointPropSlot.Roof);
				Add(parts, 0, 0, h - 3.2, 2.2, 0.16, 0.16, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.WindTurbine:
			{
				double h = Math.Max(10.0, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.WindTurbineDefaultHeightMeters));
				double blade = Math.Min(8.0, h * 0.25);
				double hub = h - blade;
				Add(parts, 0, 0, 0, 0.55, 0.55, hub, PointPropSlot.Wall);
				Add(parts, 0, 0, hub, 1.6, 1.2, 0.8, PointPropSlot.Roof);
				Add(parts, 0.9, 0, hub - blade, 0.35, 0.3, 2 * blade, PointPropSlot.Roof);
				Add(parts, 0.9, 0, hub - 0.15, 0.35, 2 * blade, 0.3, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.SolarPanel:
			{
				double panelTop = RealisticDimensions.SolarPanelHeightMeters;
				Add(parts, 0, 0, panelTop, RealisticDimensions.SolarPanelWidthMeters, RealisticDimensions.SolarPanelDepthMeters, RealisticDimensions.SolarPanelThicknessMeters, PointPropSlot.Roof);
				foreach (double side in new[] { -RealisticDimensions.SolarPanelWidthMeters * 0.4, RealisticDimensions.SolarPanelWidthMeters * 0.4 })
					Add(parts, side, 0, 0, 0.12, 0.12, panelTop, PointPropSlot.Wall);
				break;
			}
			case OsmPointKind.WaysideCross:
			{
				double h = Math.Max(1.6, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.WaysideCrossHeightMeters));
				Add(parts, 0, 0, 0, 0.7, 0.7, 0.3, PointPropSlot.Wall);
				Add(parts, 0, 0, 0.3, 0.16, 0.16, h - 0.3, PointPropSlot.Wall);
				Add(parts, 0, 0, Math.Max(0.6, h - 0.8), 1.1, 0.14, 0.14, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.WaysideShrine:
			{
				double h = Math.Max(1.4, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.WaysideShrineHeightMeters));
				Add(parts, 0, 0, 0, 0.9, 0.6, 0.4, PointPropSlot.Wall);
				Add(parts, 0, 0, 0.4, 0.8, 0.5, h - 0.65, PointPropSlot.Wall);
				Add(parts, 0, 0, h - 0.25, 1.2, 0.9, 0.25, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.Pyramid:
			{
				double tier = RealisticDimensions.PyramidTierHeightMeters;
				Add(parts, 0, 0, 0, RealisticDimensions.PyramidBaseMeters, RealisticDimensions.PyramidBaseMeters, tier, PointPropSlot.Wall);
				Add(parts, 0, 0, tier, RealisticDimensions.PyramidBaseMeters * 0.7, RealisticDimensions.PyramidBaseMeters * 0.7, tier, PointPropSlot.Wall);
				Add(parts, 0, 0, 2 * tier, RealisticDimensions.PyramidBaseMeters * 0.4, RealisticDimensions.PyramidBaseMeters * 0.4, tier, PointPropSlot.Wall);
				break;
			}
			case OsmPointKind.FireHydrant:
				Add(parts, 0, 0, 0, RealisticDimensions.FireHydrantSizeMeters, RealisticDimensions.FireHydrantSizeMeters, RealisticDimensions.FireHydrantHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, 0, RealisticDimensions.FireHydrantHeightMeters, 0.18, 0.18, 0.15, PointPropSlot.Roof);
				Add(parts, 0, 0, 0.42, 0.48, 0.14, 0.14, PointPropSlot.Roof);
				break;

			case OsmPointKind.Billboard:
			{
				double postTop = RealisticDimensions.BillboardPostHeightMeters;
				double halfSpacing = RealisticDimensions.BillboardPostSpacingMeters;
				foreach (double side in new[] { -halfSpacing, halfSpacing })
					Add(parts, side, 0, 0, 0.2, 0.2, postTop, PointPropSlot.Wall);
				Add(parts, 0, 0, RealisticDimensions.BillboardPanelBottomMeters, RealisticDimensions.BillboardPanelWidthMeters, 0.2, RealisticDimensions.BillboardPanelHeightMeters, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.AdvertisingColumn:
				Add(parts, 0, 0, 0, RealisticDimensions.AdvertisingColumnBaseMeters, RealisticDimensions.AdvertisingColumnBaseMeters, 0.25, PointPropSlot.Wall);
				Add(parts, 0, 0, 0.25, RealisticDimensions.AdvertisingColumnDiameterMeters, RealisticDimensions.AdvertisingColumnDiameterMeters, RealisticDimensions.AdvertisingColumnHeightMeters - 0.5, PointPropSlot.Wall);
				Add(parts, 0, 0, RealisticDimensions.AdvertisingColumnHeightMeters - 0.25, RealisticDimensions.AdvertisingColumnBaseMeters, RealisticDimensions.AdvertisingColumnBaseMeters, 0.25, PointPropSlot.Roof);
				break;

			case OsmPointKind.Flagpole:
			{
				double h = Math.Max(3.0, RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.FlagpoleDefaultHeightMeters));
				Add(parts, 0, 0, 0, 0.5, 0.5, 0.3, PointPropSlot.Wall);
				Add(parts, 0, 0, 0.3, 0.08, 0.08, h - 0.3, PointPropSlot.Wall);
				Add(parts, RealisticDimensions.FlagWidthMeters * 0.5 + 0.04, 0, h - RealisticDimensions.FlagHeightMeters - 0.2, RealisticDimensions.FlagWidthMeters, 0.06, RealisticDimensions.FlagHeightMeters, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.PosterBox:
				Add(parts, 0, 0, 0, 0.1, 0.1, RealisticDimensions.PosterBoxPostHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, 0, RealisticDimensions.PosterBoxBottomMeters, RealisticDimensions.PosterBoxWidthMeters, 0.2, RealisticDimensions.PosterBoxHeightMeters, PointPropSlot.Roof);
				break;

			case OsmPointKind.InformationBoard:
			{
				double halfWidth = RealisticDimensions.InformationBoardWidthMeters * 0.5 - 0.1;
				foreach (double side in new[] { -halfWidth, halfWidth })
					Add(parts, side, 0, 0, 0.08, 0.08, RealisticDimensions.InformationBoardPostHeightMeters, PointPropSlot.Wall);
				Add(parts, 0, 0, RealisticDimensions.InformationBoardBottomMeters, RealisticDimensions.InformationBoardWidthMeters, 0.08, RealisticDimensions.InformationBoardHeightMeters, PointPropSlot.Roof);
				break;
			}
			case OsmPointKind.StreetLamp:
			{
				double h = RealisticDimensions.PointHeightMeters(point.HeightMeters, RealisticDimensions.StreetLampHeightMeters);
				Add(parts, 0, 0, 0, 0.12, 0.12, h, PointPropSlot.Wall, Across: true);
				Add(parts, RealisticDimensions.StreetLampArmLengthMeters * 0.5, 0, h - 0.2, RealisticDimensions.StreetLampArmLengthMeters, 0.1, 0.1, PointPropSlot.Wall, Across: true);
				Add(parts, RealisticDimensions.StreetLampArmLengthMeters, 0, h - 0.32, 0.5, 0.26, 0.14, PointPropSlot.Roof, Across: true);
				break;
			}
		}

		return parts;
	}

	private static void Add(
		List<PointPropPart> parts,
		double localX,
		double localZ,
		double bottomMeters,
		double sizeXMeters,
		double sizeZMeters,
		double heightMeters,
		PointPropSlot slot,
		bool Across = false)
	{
		if (heightMeters > 0.001 && sizeXMeters > 0.001 && sizeZMeters > 0.001)
			parts.Add(new PointPropPart(localX, localZ, bottomMeters, sizeXMeters, sizeZMeters, heightMeters, slot, Across));
	}
}
