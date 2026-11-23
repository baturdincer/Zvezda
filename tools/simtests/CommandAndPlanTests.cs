using System.Collections.Generic;
using System.Linq;
using Xunit;
using Zvezda.AI;

namespace Zvezda.SimTests
{
    public class GameCommandTests
    {
        [Fact]
        public void Every_command_kind_round_trips()
        {
            foreach (CommandKind kind in System.Enum.GetValues(typeof(CommandKind)))
            {
                var cmd = new GameCommand { Kind = kind, A = 12, B = 300, C = 7, X = -33.5f, Z = 41.2f, Ids = new[] { 5, 6, 7 } };
                Assert.True(GameCommand.TryDecode(cmd.Encode(), out var back), kind.ToString());
                Assert.Equal(kind, back.Kind);
                Assert.Equal((12, 300, 7), (back.A, back.B, back.C));
                Assert.Equal(-33.5f, back.X); Assert.Equal(41.2f, back.Z, 1);
                Assert.Equal(new[] { 5, 6, 7 }, back.Ids);
            }
        }

        [Fact]
        public void Large_unit_and_tech_indexes_survive_encoding()
        {
            var train = new GameCommand { Kind = CommandKind.Train, A = 4001, B = 255, C = 20 };       // unit type 255: no 4-bit limit
            Assert.True(GameCommand.TryDecode(train.Encode(), out var t)); Assert.Equal(255, t.B);
            var research = new GameCommand { Kind = CommandKind.Research, A = 9, B = 200 };            // technology 200: no 31-bit limit
            Assert.True(GameCommand.TryDecode(research.Encode(), out var r)); Assert.Equal(200, r.B);
        }

        [Theory]
        [InlineData("")] [InlineData("garbage")] [InlineData("1|2|3|4|5|6")] [InlineData("0|0|0|0|0|0|")] [InlineData("99|0|0|0|0|0|")]
        [InlineData("1|0|0|0|NaN|0|")] [InlineData("1|0|0|0|Infinity|0|")] [InlineData("1|x|0|0|0|0|")] [InlineData("1|0|0|0|0|0|1,0")]
        [InlineData("1|0|0|0|0|0|-4")] [InlineData("1|0|0|0|0|0|1,,2")]
        public void Malformed_payloads_are_rejected(string payload)
        {
            Assert.False(GameCommand.TryDecode(payload, out _));
        }

        [Fact]
        public void Too_many_ids_or_too_long_a_payload_is_rejected()
        {
            var ids = Enumerable.Range(1, GameCommand.MaxIds + 1).ToArray();
            Assert.False(GameCommand.TryDecode(new GameCommand { Kind = CommandKind.Move, Ids = ids }.Encode(), out _));
            Assert.False(GameCommand.TryDecode(new string('1', 401), out _));
        }

        [Fact]
        public void Split_chunks_large_selections_and_offsets_formation_slots()
        {
            var ids = Enumerable.Range(1, 45).ToList();
            var parts = GameCommand.Split(new GameCommand { Kind = CommandKind.Move, X = 1, Z = 2 }, ids);
            Assert.Equal(new[] { 20, 20, 5 }, parts.Select(p => p.Ids.Length).ToArray());
            Assert.Equal(new[] { 0, 20, 40 }, parts.Select(p => p.C).ToArray());
            Assert.Equal(ids, parts.SelectMany(p => p.Ids).ToList());
        }
    }

    public class PlanValidatorTests
    {
        static readonly GameCatalog Catalog = Data.Real();

        static ActionPlan Plan(params AiAction[] actions) => new ActionPlan { summary = "s", confidence = 0.5f, actions = actions.ToList() };
        static AiAction Train(string unit, int count) => new AiAction { action_type = "TRAIN_UNIT", unit_type = unit, count = count, reason = "r" };

        [Fact]
        public void A_valid_plan_passes_and_every_action_type_is_known()
        {
            var plan = Plan(Train("bronebojshchik", 4),
                new AiAction { action_type = "BUILD", building_type = "kommunalka", target_zone = "west_mine", reason = "r" },
                new AiAction { action_type = "MOVE_GROUP", target_zone = "west_mine", reason = "r" },
                new AiAction { action_type = "RESEARCH", tech_id = "ap_rounds", reason = "r" },
                new AiAction { action_type = "ASSIGN_WORKERS", resource = "oil", count = 2, reason = "r" });
            Assert.Empty(PlanValidator.Validate(plan, Catalog));
        }

        [Fact]
        public void Structural_violations_are_reported()
        {
            Assert.NotEmpty(PlanValidator.Validate(null, Catalog));
            Assert.Contains(PlanValidator.Validate(Plan(Train("death_star", 1)), Catalog), e => e.Contains("unknown unit"));
            Assert.Contains(PlanValidator.Validate(Plan(Train("t34", 21)), Catalog), e => e.Contains("count"));
            Assert.Contains(PlanValidator.Validate(Plan(Train("t34", 0)), Catalog), e => e.Contains("count"));
            Assert.Contains(PlanValidator.Validate(Plan(new AiAction { action_type = "LAUNCH_NUKE", reason = "r" }), Catalog), e => e.Contains("unknown action type"));
            Assert.Contains(PlanValidator.Validate(Plan(new AiAction { action_type = "BUILD", building_type = "assembly", reason = "r" }), Catalog), e => e.Contains("not buildable"));
            Assert.Contains(PlanValidator.Validate(Plan(new AiAction { action_type = "TRAIN_UNIT", unit_type = "t34", count = 1, tech_id = "ap_rounds", reason = "r" }), Catalog), e => e.Contains("unexpected field tech_id"));
            Assert.Contains(PlanValidator.Validate(Plan(new AiAction { action_type = "ASSIGN_WORKERS", resource = "gold", count = 1, reason = "r" }), Catalog), e => e.Contains("steel, coal, oil"));
            Assert.Contains(PlanValidator.Validate(Plan(Enumerable.Repeat(Train("t34", 1), 9).ToArray()), Catalog), e => e.Contains("between 1 and 8"));
            Assert.Contains(PlanValidator.Validate(new ActionPlan { summary = "s", confidence = 1.5f, actions = new List<AiAction> { Train("t34", 1) } }, Catalog), e => e.Contains("confidence"));
        }

        [Fact]
        public void The_check_follows_the_data_new_content_is_accepted_without_code_changes()
        {
            var d = Data.ReadAll(); Data.AddResource(d, "grain", 5);
            var units = Data.AddUnits(d, 18, "grain"); var techs = Data.AddTechs(d, 44);
            var c = Data.Build(d);
            var plan = Plan(Train(units[17], 3),
                new AiAction { action_type = "RESEARCH", tech_id = techs[43], reason = "r" },
                new AiAction { action_type = "ASSIGN_WORKERS", resource = "grain", count = 2, reason = "r" });
            Assert.Empty(PlanValidator.Validate(plan, c));
            Assert.NotEmpty(PlanValidator.Validate(plan, Catalog));        // the shipped data knows none of it
        }
    }
}
