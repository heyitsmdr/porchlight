package sim

import (
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

func (n *Neighborhood) plotToProto(p *Plot, now time.Time) *pb.Plot {
	out := plotToProto(p, now)
	out.StreetId = int32(p.Street)
	out.HouseSize, out.MaxHouseSize = string(p.HouseSize), string(p.MaxHouse)
	out.FrontYard = int32(p.Site.FrontYard)
	out.DoorX, out.DoorZ, out.StorageReach = float32(p.Door.X), float32(p.Door.Z), storageReach
	return out
}

func plotToProto(p *Plot, now time.Time) *pb.Plot {
	out := &pb.Plot{
		Width:       int32(p.Width),
		Height:      int32(p.Height),
		Id:          int32(p.ID),
		HouseNumber: int32(p.Number),
		OwnerId:     p.OwnerID,
		OwnerName:   p.OwnerName,
		MailFlagUp:  p.mailFlagUp,
		MailboxOpen: p.mailboxOpen,
	}
	for i := range p.Tiles {
		if p.Tiles[i].Box {
			out.Tiles = append(out.Tiles, tileToProto(&p.Tiles[i], now))
		}
	}
	return out
}

func tileToProto(t *Tile, now time.Time) *pb.Tile {
	out := &pb.Tile{X: int32(t.X), Y: int32(t.Y), GardenBox: t.Box}
	if t.Crop != nil {
		out.Crop = &pb.Crop{
			Kind:        t.Crop.Kind,
			Stage:       stageToProto(t.Crop.StageAt(now)),
			PlantedAtMs: t.Crop.PlantedAt.UnixMilli(),
			RipeAtMs:    t.Crop.RipeAt.UnixMilli(),
		}
	}
	return out
}

func stageToProto(s Stage) pb.CropStage {
	switch s {
	case StageSeed:
		return pb.CropStage_CROP_STAGE_SEED
	case StageSprout:
		return pb.CropStage_CROP_STAGE_SPROUT
	case StageGrowing:
		return pb.CropStage_CROP_STAGE_GROWING
	case StageRipe:
		return pb.CropStage_CROP_STAGE_RIPE
	}
	return pb.CropStage_CROP_STAGE_UNSPECIFIED
}
