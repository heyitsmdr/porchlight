package sim

import (
	"time"

	"github.com/heyitsmdr/porchlight/server/internal/pb"
)

func plotToProto(p *Plot, now time.Time) *pb.Plot {
	out := &pb.Plot{Width: int32(p.Width), Height: int32(p.Height)}
	out.Tiles = make([]*pb.Tile, len(p.Tiles))
	for i := range p.Tiles {
		out.Tiles[i] = tileToProto(&p.Tiles[i], now)
	}
	return out
}

func tileToProto(t *Tile, now time.Time) *pb.Tile {
	out := &pb.Tile{X: int32(t.X), Y: int32(t.Y)}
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
