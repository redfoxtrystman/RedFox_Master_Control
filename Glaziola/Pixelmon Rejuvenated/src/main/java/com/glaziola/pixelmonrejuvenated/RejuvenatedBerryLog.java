package com.glaziola.pixelmonrejuvenated;

import net.minecraft.core.BlockPos;
import net.minecraft.core.Direction;
import net.minecraft.world.item.context.BlockPlaceContext;
import net.minecraft.world.level.BlockGetter;
import net.minecraft.world.level.LevelAccessor;
import net.minecraft.world.level.block.Block;
import net.minecraft.world.level.block.WallBlock;
import net.minecraft.world.level.block.state.BlockBehaviour;
import net.minecraft.world.level.block.state.BlockState;
import net.minecraft.world.level.block.state.properties.WallSide;
import net.minecraft.world.level.material.Fluids;
import net.neoforged.neoforge.registries.DeferredBlock;
import net.neoforged.neoforge.registries.DeferredRegister;

/** Berry log branches join other berry logs and leaves, never ordinary walls or solid cubes. */
public final class RejuvenatedBerryLog extends WallBlock {
    public RejuvenatedBerryLog(BlockBehaviour.Properties properties) {
        super(properties);
    }

    private static WallSide branch(BlockState neighbor) {
        Block block = neighbor.getBlock();
        return block instanceof RejuvenatedBerryLog || block instanceof RejuvenatedBerryLeaves
            ? WallSide.LOW : WallSide.NONE;
    }

    private static BlockState branches(BlockState state, BlockGetter level, BlockPos pos) {
        return state.setValue(UP, true)
            .setValue(NORTH_WALL, branch(level.getBlockState(pos.north())))
            .setValue(EAST_WALL, branch(level.getBlockState(pos.east())))
            .setValue(SOUTH_WALL, branch(level.getBlockState(pos.south())))
            .setValue(WEST_WALL, branch(level.getBlockState(pos.west())));
    }

    @Override
    public BlockState getStateForPlacement(BlockPlaceContext context) {
        BlockPos pos = context.getClickedPos();
        var level = context.getLevel();
        return branches(defaultBlockState().setValue(WATERLOGGED,
            level.getFluidState(pos).getType() == Fluids.WATER), level, pos);
    }

    @Override
    protected BlockState updateShape(BlockState state, Direction direction, BlockState neighbor,
                                     LevelAccessor level, BlockPos pos, BlockPos neighborPos) {
        if (state.getValue(WATERLOGGED)) {
            level.scheduleTick(pos, Fluids.WATER, Fluids.WATER.getTickDelay(level));
        }
        BlockState updated = switch (direction) {
            case NORTH -> state.setValue(NORTH_WALL, branch(neighbor));
            case EAST -> state.setValue(EAST_WALL, branch(neighbor));
            case SOUTH -> state.setValue(SOUTH_WALL, branch(neighbor));
            case WEST -> state.setValue(WEST_WALL, branch(neighbor));
            default -> state;
        };
        return updated.setValue(UP, true);
    }

    public static DeferredBlock<Block> register(DeferredRegister.Blocks registry, String name,
                                                BlockBehaviour.Properties properties) {
        return registry.registerBlock(name, p -> (Block)new RejuvenatedBerryLog(p), properties.noOcclusion());
    }
}
