using System.Collections.Generic;
using FogWorld.Enemies;
using NUnit.Framework;
using UnityEngine;

namespace FogWorld.Tests
{
    /// <summary>
    /// EditMode tests for the enemy maths that's hard to judge by eye: aim leading, jump speed, pathfinding and
    /// waypoint paths. Run from Window > General > Test Runner > EditMode.
    /// </summary>
    public class EnemyTests
    {
        const float Tolerance = 0.01f;
        readonly List<Object> cleanup = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var o in cleanup) if (o != null) Object.DestroyImmediate(o);
            cleanup.Clear();
        }

        // ---------------------------------------------------------------- Lead aiming

        [Test]
        public void Lead_StationaryTarget_AimsStraightAtIt()
        {
            Vector2 aim = EnemyGun.LeadDirection(Vector2.zero, new Vector2(10f, 0f), Vector2.zero, 20f);
            Assert.That(Vector2.Distance(aim, Vector2.right), Is.LessThan(Tolerance));
        }

        [Test]
        public void Lead_MovingTarget_BulletMeetsTarget()
        {
            Vector2 shooter = Vector2.zero, target = new Vector2(10f, 0f), velocity = new Vector2(0f, 5f);
            const float speed = 20f;
            Vector2 aim = EnemyGun.LeadDirection(shooter, target, velocity, speed);

            // Where the bullet and target are when their distances from the shooter match.
            float t = SolveMeetTime(shooter, target, velocity, aim * speed);
            Vector2 bullet = shooter + aim * speed * t, moved = target + velocity * t;
            Assert.That(Vector2.Distance(bullet, moved), Is.LessThan(0.05f));
            Assert.That(aim.y, Is.GreaterThan(0f), "Should aim ahead of an upward-moving target.");
        }

        [Test]
        public void Lead_TargetTooFast_FallsBackToDirectAim()
        {
            // Target runs directly away faster than the bullet: can never be caught.
            Vector2 aim = EnemyGun.LeadDirection(Vector2.zero, new Vector2(10f, 0f), new Vector2(50f, 0f), 20f);
            Assert.That(Vector2.Distance(aim, Vector2.right), Is.LessThan(Tolerance));
        }

        static float SolveMeetTime(Vector2 shooter, Vector2 target, Vector2 targetVelocity, Vector2 bulletVelocity)
        {
            // Search the time at which bullet and target are closest.
            float best = 0f, bestDistance = float.MaxValue;
            for (float t = 0f; t < 5f; t += 0.0005f)
            {
                float d = Vector2.Distance(shooter + bulletVelocity * t, target + targetVelocity * t);
                if (d >= bestDistance) continue;
                bestDistance = d;
                best = t;
            }
            return best;
        }

        // ---------------------------------------------------------------- Jumping

        [Test]
        public void JumpSpeed_ReachesRequestedHeight()
        {
            const float gravity = 9.81f * 3.2f, height = 2.6f;
            float v = GroundMotor.JumpSpeedFor(height, gravity);
            float peak = v * v / (2f * gravity);
            Assert.That(peak, Is.EqualTo(height).Within(Tolerance));
        }

        // ---------------------------------------------------------------- Flight pathfinding

        [Test]
        public void Pathfinder_OpenSpace_EndsExactlyAtGoal()
        {
            var path = FlightPathfinder.FindPath(Vector2.zero, new Vector2(5f, 3f), 0.5f, _ => false);
            Assert.That(path.Count, Is.GreaterThan(0));
            Assert.That(path[path.Count - 1], Is.EqualTo(new Vector2(5f, 3f)));
        }

        [Test]
        public void Pathfinder_GoesAroundWall()
        {
            // A vertical wall at x in [2, 3) from y = -5 to 5, with the goal straight behind it.
            bool Wall(Vector2 p) => p.x >= 2f && p.x < 3f && p.y > -5f && p.y < 5f;
            var path = FlightPathfinder.FindPath(Vector2.zero, new Vector2(5f, 0f), 0.5f, Wall);

            Assert.That(path[path.Count - 1], Is.EqualTo(new Vector2(5f, 0f)));
            foreach (var point in path) Assert.That(Wall(point), Is.False, $"Path goes through the wall at {point}.");
            float highest = 0f;
            foreach (var point in path) highest = Mathf.Max(highest, Mathf.Abs(point.y));
            Assert.That(highest, Is.GreaterThan(4.9f), "Path should go over or under the wall's end.");
        }

        [Test]
        public void Pathfinder_UnreachableGoal_ReturnsPartialPathTowardIt()
        {
            // Goal sealed inside a box: path should get as close as it can instead of returning nothing.
            bool Box(Vector2 p) => Mathf.Abs(p.x - 6f) < 1.5f && Mathf.Abs(p.y) < 1.5f && !(Mathf.Abs(p.x - 6f) < 0.5f && Mathf.Abs(p.y) < 0.5f);
            var path = FlightPathfinder.FindPath(Vector2.zero, new Vector2(6.1f, 0.1f), 0.5f, Box, 500);
            Assert.That(path.Count, Is.GreaterThan(0));
            Assert.That(Vector2.Distance(path[path.Count - 1], new Vector2(6f, 0f)), Is.LessThan(2.5f));
        }

        // ---------------------------------------------------------------- Waypoint paths

        WaypointPath MakePath(Vector2[] points, SegmentShape shape)
        {
            var go = new GameObject("Path Test");
            cleanup.Add(go);
            var path = go.AddComponent<WaypointPath>();
            var shapes = new SegmentShape[points.Length];
            var outs = new Vector2[points.Length];
            var ins = new Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                shapes[i] = shape;
                outs[i] = new Vector2(1f, 1f);
                ins[i] = new Vector2(-1f, 1f);
            }
            path.Bake(points, shapes, outs, ins);
            return path;
        }

        [Test]
        public void Path_Linear_LengthIsLoopPerimeter()
        {
            var path = MakePath(new[] { Vector2.zero, new Vector2(4f, 0f), new Vector2(4f, 3f) }, SegmentShape.Linear);
            Assert.That(path.Length, Is.EqualTo(4f + 3f + 5f).Within(Tolerance));
        }

        [Test]
        public void Path_EvaluateWrapsAroundTheLoop()
        {
            var path = MakePath(new[] { Vector2.zero, new Vector2(4f, 0f) }, SegmentShape.Linear);
            Assert.That(Vector2.Distance(path.Evaluate(2f), new Vector2(2f, 0f)), Is.LessThan(Tolerance));
            Assert.That(Vector2.Distance(path.Evaluate(path.Length + 2f), new Vector2(2f, 0f)), Is.LessThan(Tolerance));
            Assert.That(Vector2.Distance(path.Evaluate(-2f), new Vector2(2f, 0f)), Is.LessThan(Tolerance)); // Coming back.
        }

        [TestCase(SegmentShape.Bezier)]
        [TestCase(SegmentShape.Curved)]
        public void Path_CurvesPassThroughEveryWaypoint(SegmentShape shape)
        {
            var points = new[] { Vector2.zero, new Vector2(4f, 0f), new Vector2(4f, 4f), new Vector2(0f, 4f) };
            var path = MakePath(points, shape);
            foreach (var point in points)
            {
                float d = path.ClosestDistance(point);
                Assert.That(Vector2.Distance(path.Evaluate(d), point), Is.LessThan(0.05f), $"{shape} path misses {point}.");
            }
        }

        [Test]
        public void Path_ClosestDistance_FindsNearestPoint()
        {
            var path = MakePath(new[] { Vector2.zero, new Vector2(10f, 0f) }, SegmentShape.Linear);
            float d = path.ClosestDistance(new Vector2(3f, 2f));
            Assert.That(Vector2.Distance(path.Evaluate(d), new Vector2(3f, 0f)), Is.LessThan(Tolerance));
        }

        [Test]
        public void Bezier_EndpointsAreExact()
        {
            Vector2 a = new Vector2(1f, 2f), b = new Vector2(5f, -3f);
            Assert.That(WaypointPath.Bezier(a, a + Vector2.up, b + Vector2.down, b, 0f), Is.EqualTo(a));
            Assert.That(Vector2.Distance(WaypointPath.Bezier(a, a + Vector2.up, b + Vector2.down, b, 1f), b), Is.LessThan(Tolerance));
        }

        // ---------------------------------------------------------------- Groups

        [Test]
        public void Groups_SameGroupAreAllies_NullGroupHasNone()
        {
            var group = ScriptableObject.CreateInstance<EnemyGroup>();
            cleanup.Add(group);
            var a = MakeEnemy(group);
            var b = MakeEnemy(group);
            var loner = MakeEnemy(null);

            Assert.That(EnemyGroup.AreAllies(a, b), Is.True);
            Assert.That(EnemyGroup.AreAllies(a, loner), Is.False);
            Assert.That(EnemyGroup.AreAllies(loner, MakeEnemy(null)), Is.False, "No group means no allies.");
            Assert.That(EnemyGroup.IsAlly(group, b.GetComponent<Collider2D>()), Is.True);
            Assert.That(EnemyGroup.IsAlly(null, b.GetComponent<Collider2D>()), Is.False, "Player bullets (no group) hit everyone.");
        }

        Enemy MakeEnemy(EnemyGroup group)
        {
            var go = new GameObject("Enemy Test");
            cleanup.Add(go);
            go.AddComponent<BoxCollider2D>();
            var enemy = go.AddComponent<FogWorld.World.TargetDummy>();
            enemy.group = group;
            return enemy;
        }
    }
}
