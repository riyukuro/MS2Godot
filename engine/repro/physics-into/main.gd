extends Node
# The non-allocating space state queries (*_into with a reused result object, Godot 4.8 / engine patch 0008) against
# the Dictionary/Array forms on the same random scene: every field each form returns must be the same. 3D and 2D.
# Then the time per call of both forms. Prints INTO3D / INTO2D / TIME lines; exits 1 on any difference or when the
# engine lacks the *_into methods. The engine has no test for these; this is the equivalence check.
# The result classes are made with ClassDB and called dynamically so the script also loads on an engine without them.

const SEED := 1137
const BODIES := 60
const QUERIES := 3000
const TIMED := 20000

var rng := RandomNumberGenerator.new()
var wrong := 0
var checks := 0
var frames := 0


func _ready() -> void:
	rng.seed = SEED
	if not ClassDB.class_exists("PhysicsIntersectRayResult3D") or not ClassDB.class_exists("PhysicsIntersectRayResult2D"):
		print("INTO missing: this engine has no *_into space state queries")
		get_tree().quit(1)
		return
	_build_3d()
	_build_2d()


func _physics_process(_delta: float) -> void:
	frames += 1
	if frames < 3: # let the bodies reach the broadphase
		return
	set_physics_process(false)
	var w3 := wrong
	var c3 := checks
	_check_3d(get_viewport().world_3d.direct_space_state)
	print("INTO3D checks=%d wrong=%d" % [checks - c3, wrong - w3])
	var w2 := wrong
	var c2 := checks
	_check_2d(get_viewport().world_2d.direct_space_state)
	print("INTO2D checks=%d wrong=%d" % [checks - c2, wrong - w2])
	_time_3d(get_viewport().world_3d.direct_space_state)
	print("INTO total checks=%d wrong=%d" % [checks, wrong])
	get_tree().quit(0 if wrong == 0 else 1)


func _same(what: String, a: Variant, b: Variant) -> void:
	checks += 1
	var ok: bool = a == b
	if not ok and (a is float or a is Vector3 or a is Vector2):
		ok = is_equal_approx(a, b) if a is float else a.is_equal_approx(b)
	if not ok:
		wrong += 1
		if wrong <= 20:
			print("wrong %s: %s vs %s" % [what, a, b])


# --- 3D ---

func _rv3(r: float) -> Vector3:
	return Vector3(rng.randf_range(-r, r), rng.randf_range(-r, r), rng.randf_range(-r, r))


func _rbasis() -> Basis:
	return Basis.from_euler(_rv3(PI))


func _shape3(mesh_ok: bool) -> Shape3D:
	match rng.randi_range(0, 4 if mesh_ok else 3):
		0:
			var b := BoxShape3D.new()
			b.size = Vector3(rng.randf_range(0.2, 3), rng.randf_range(0.2, 3), rng.randf_range(0.2, 3))
			return b
		1:
			var s := SphereShape3D.new()
			s.radius = rng.randf_range(0.2, 1.5)
			return s
		2:
			var c := CapsuleShape3D.new()
			c.radius = rng.randf_range(0.2, 0.8)
			c.height = c.radius * 2 + rng.randf_range(0.1, 2)
			return c
		3:
			var v := ConvexPolygonShape3D.new()
			var pts := PackedVector3Array()
			for i in 8:
				pts.append(_rv3(1.2))
			v.points = pts
			return v
		_:
			var m := ConcavePolygonShape3D.new()
			var tri := PackedVector3Array()
			for i in 12:
				var o := _rv3(2)
				tri.append_array([o, o + _rv3(1.5), o + _rv3(1.5)])
			m.set_faces(tri)
			m.backface_collision = rng.randf() < 0.5
			return m


func _build_3d() -> void:
	for i in BODIES:
		var body := StaticBody3D.new()
		body.collision_layer = 1 << rng.randi_range(0, 3)
		body.transform = Transform3D(_rbasis(), _rv3(10))
		for k in rng.randi_range(1, 2):
			var cs := CollisionShape3D.new()
			cs.shape = _shape3(true)
			cs.transform = Transform3D(_rbasis(), _rv3(1))
			body.add_child(cs)
		add_child(body)


func _ray3() -> PhysicsRayQueryParameters3D:
	var q := PhysicsRayQueryParameters3D.create(_rv3(14), _rv3(14), 0xffffffff if rng.randf() < 0.5 else 1 << rng.randi_range(0, 3))
	q.hit_from_inside = rng.randf() < 0.3
	q.hit_back_faces = rng.randf() < 0.7
	return q


func _shape_query3() -> PhysicsShapeQueryParameters3D:
	var q := PhysicsShapeQueryParameters3D.new()
	q.shape = _shape3(false)
	q.transform = Transform3D(_rbasis(), _rv3(11))
	q.motion = _rv3(4) if rng.randf() < 0.7 else Vector3.ZERO
	q.margin = rng.randf_range(0, 0.1)
	q.collision_mask = 0xffffffff if rng.randf() < 0.5 else 1 << rng.randi_range(0, 3)
	return q


func _check_3d(space: Variant) -> void:
	var ray: Variant = ClassDB.instantiate("PhysicsIntersectRayResult3D")
	var shp: Variant = ClassDB.instantiate("PhysicsIntersectShapeResult3D")
	var pnt: Variant = ClassDB.instantiate("PhysicsIntersectPointResult3D")
	var cast: Variant = ClassDB.instantiate("PhysicsCastMotionResult3D")
	var col: Variant = ClassDB.instantiate("PhysicsCollideShapeResult3D")
	var rest: Variant = ClassDB.instantiate("PhysicsGetRestInfoResult3D")
	_same("shape default max", shp.max_intersections, 32)
	for n in QUERIES:
		var max_n := rng.randi_range(1, 8)
		# ray
		var rq := _ray3()
		var d: Dictionary = space.intersect_ray(rq)
		var hit: bool = space.intersect_ray_into(rq, ray)
		_same("ray hit", hit, not d.is_empty())
		if hit and not d.is_empty():
			_same("ray position", ray.position, d.position)
			_same("ray normal", ray.normal, d.normal)
			_same("ray rid", ray.collider_rid, d.rid)
			_same("ray id", ray.collider_id, d.collider_id)
			_same("ray collider", ray.collider, d.collider)
			_same("ray shape", ray.collider_shape, d.shape)
			_same("ray face", ray.collider_face_index, d.face_index)
		# shape intersect (the result keeps max_n)
		var sq := _shape_query3()
		shp.max_intersections = max_n
		var a: Array = space.intersect_shape(sq, max_n)
		_same("shape any", space.intersect_shape_into(sq, shp), not a.is_empty())
		_same("shape count", shp.get_intersection_count(), a.size())
		for i in mini(a.size(), shp.get_intersection_count()):
			_same("shape rid", shp.get_collider_rid(i), a[i].rid)
			_same("shape id", shp.get_collider_id(i), a[i].collider_id)
			_same("shape collider", shp.get_collider(i), a[i].collider)
			_same("shape shape", shp.get_collider_shape(i), a[i].shape)
		# cast motion: [] when the cast fails, else [safe, unsafe]; the _into form is true only for a hit (safe < 1)
		var cm: PackedFloat32Array = space.cast_motion(sq)
		var cm_hit: bool = space.cast_motion_into(sq, cast)
		_same("cast hit", cm_hit, cm.size() == 2 and cm[0] < 1.0)
		if cm.size() == 2:
			_same("cast safe", cast.safe_fraction, cm[0])
			_same("cast unsafe", cast.unsafe_fraction, cm[1])
		# collide shape: pairs of points
		col.max_collisions = max_n
		var cp: Array = space.collide_shape(sq, max_n)
		_same("collide any", space.collide_shape_into(sq, col), not cp.is_empty())
		_same("collide count", col.get_collision_count() * 2, cp.size())
		for i in mini(cp.size() / 2, col.get_collision_count()):
			_same("collide on query", col.get_point_on_queried_shape(i), cp[i * 2])
			_same("collide on other", col.get_point_on_colliding_shape(i), cp[i * 2 + 1])
		# rest info
		var ri: Dictionary = space.get_rest_info(sq)
		var r_hit: bool = space.get_rest_info_into(sq, rest)
		_same("rest hit", r_hit, not ri.is_empty())
		if r_hit and not ri.is_empty():
			_same("rest point", rest.point, ri.point)
			_same("rest normal", rest.normal, ri.normal)
			_same("rest rid", rest.collider_rid, ri.rid)
			_same("rest id", rest.collider_id, ri.collider_id)
			_same("rest shape", rest.collider_shape, ri.shape)
			_same("rest velocity", rest.collider_velocity, ri.linear_velocity)
		# point
		var pq := PhysicsPointQueryParameters3D.new()
		pq.position = _rv3(11)
		pnt.max_intersections = max_n
		var pa: Array = space.intersect_point(pq, max_n)
		_same("point any", space.intersect_point_into(pq, pnt), not pa.is_empty())
		_same("point count", pnt.get_intersection_count(), pa.size())
		for i in mini(pa.size(), pnt.get_intersection_count()):
			_same("point rid", pnt.get_collider_rid(i), pa[i].rid)
			_same("point id", pnt.get_collider_id(i), pa[i].collider_id)
			_same("point shape", pnt.get_collider_shape(i), pa[i].shape)


func _time_3d(space: Variant) -> void:
	var rays: Array = []
	var shapes: Array = []
	for i in 64:
		rays.append(_ray3())
		shapes.append(_shape_query3())
	var ray: Variant = ClassDB.instantiate("PhysicsIntersectRayResult3D")
	var shp: Variant = ClassDB.instantiate("PhysicsIntersectShapeResult3D")
	shp.max_intersections = 16
	var rest: Variant = ClassDB.instantiate("PhysicsGetRestInfoResult3D")
	var t := Time.get_ticks_usec()
	for i in TIMED:
		var d: Dictionary = space.intersect_ray(rays[i & 63])
		if not d.is_empty():
			var _p: Vector3 = d.position
	var ray_old := Time.get_ticks_usec() - t
	t = Time.get_ticks_usec()
	for i in TIMED:
		if space.intersect_ray_into(rays[i & 63], ray):
			var _p: Vector3 = ray.position
	var ray_into := Time.get_ticks_usec() - t
	t = Time.get_ticks_usec()
	for i in TIMED:
		var a: Array = space.intersect_shape(shapes[i & 63], 16)
		for k in a.size():
			var _r: RID = a[k].rid
	var shape_old := Time.get_ticks_usec() - t
	t = Time.get_ticks_usec()
	for i in TIMED:
		space.intersect_shape_into(shapes[i & 63], shp)
		for k in shp.get_intersection_count():
			var _r: RID = shp.get_collider_rid(k)
	var shape_into := Time.get_ticks_usec() - t
	t = Time.get_ticks_usec()
	for i in TIMED:
		var d: Dictionary = space.get_rest_info(shapes[i & 63])
		if not d.is_empty():
			var _p: Vector3 = d.point
	var rest_old := Time.get_ticks_usec() - t
	t = Time.get_ticks_usec()
	for i in TIMED:
		if space.get_rest_info_into(shapes[i & 63], rest):
			var _p: Vector3 = rest.point
	var rest_into := Time.get_ticks_usec() - t
	var ns := func(us: int) -> int: return us * 1000 / TIMED
	print("TIME ns/call (GDScript caller) ray old=%d into=%d shape16 old=%d into=%d rest old=%d into=%d" % [
		ns.call(ray_old), ns.call(ray_into), ns.call(shape_old), ns.call(shape_into), ns.call(rest_old), ns.call(rest_into)])


# --- 2D ---

func _rv2(r: float) -> Vector2:
	return Vector2(rng.randf_range(-r, r), rng.randf_range(-r, r))


func _shape2(seg_ok: bool) -> Shape2D:
	match rng.randi_range(0, 4 if seg_ok else 3):
		0:
			var b := RectangleShape2D.new()
			b.size = Vector2(rng.randf_range(4, 60), rng.randf_range(4, 60))
			return b
		1:
			var c := CircleShape2D.new()
			c.radius = rng.randf_range(4, 30)
			return c
		2:
			var p := CapsuleShape2D.new()
			p.radius = rng.randf_range(4, 16)
			p.height = p.radius * 2 + rng.randf_range(2, 40)
			return p
		3:
			var v := ConvexPolygonShape2D.new()
			var pts := PackedVector2Array()
			for i in 7:
				pts.append(_rv2(25))
			v.set_point_cloud(pts)
			return v
		_:
			var m := ConcavePolygonShape2D.new()
			var seg := PackedVector2Array()
			for i in 6:
				var o := _rv2(40)
				seg.append_array([o, o + _rv2(30)])
			m.segments = seg
			return m


func _build_2d() -> void:
	for i in BODIES:
		var body := StaticBody2D.new()
		body.collision_layer = 1 << rng.randi_range(0, 3)
		body.transform = Transform2D(rng.randf_range(-PI, PI), _rv2(200))
		for k in rng.randi_range(1, 2):
			var cs := CollisionShape2D.new()
			cs.shape = _shape2(true)
			cs.transform = Transform2D(rng.randf_range(-PI, PI), _rv2(20))
			body.add_child(cs)
		add_child(body)


func _check_2d(space: Variant) -> void:
	var ray: Variant = ClassDB.instantiate("PhysicsIntersectRayResult2D")
	var shp: Variant = ClassDB.instantiate("PhysicsIntersectShapeResult2D")
	var pnt: Variant = ClassDB.instantiate("PhysicsIntersectPointResult2D")
	var cast: Variant = ClassDB.instantiate("PhysicsCastMotionResult2D")
	var col: Variant = ClassDB.instantiate("PhysicsCollideShapeResult2D")
	var rest: Variant = ClassDB.instantiate("PhysicsGetRestInfoResult2D")
	for n in QUERIES:
		var max_n := rng.randi_range(1, 8)
		var mask: int = 0xffffffff if rng.randf() < 0.5 else 1 << rng.randi_range(0, 3)
		var rq := PhysicsRayQueryParameters2D.create(_rv2(260), _rv2(260), mask)
		rq.hit_from_inside = rng.randf() < 0.3
		var d: Dictionary = space.intersect_ray(rq)
		var hit: bool = space.intersect_ray_into(rq, ray)
		_same("ray2 hit", hit, not d.is_empty())
		if hit and not d.is_empty():
			_same("ray2 position", ray.position, d.position)
			_same("ray2 normal", ray.normal, d.normal)
			_same("ray2 rid", ray.collider_rid, d.rid)
			_same("ray2 id", ray.collider_id, d.collider_id)
			_same("ray2 collider", ray.collider, d.collider)
			_same("ray2 shape", ray.collider_shape, d.shape)
		var sq := PhysicsShapeQueryParameters2D.new()
		sq.shape = _shape2(false)
		sq.transform = Transform2D(rng.randf_range(-PI, PI), _rv2(220))
		sq.motion = _rv2(60) if rng.randf() < 0.7 else Vector2.ZERO
		sq.margin = rng.randf_range(0, 2)
		sq.collision_mask = mask
		shp.max_intersections = max_n
		var a: Array = space.intersect_shape(sq, max_n)
		_same("shape2 any", space.intersect_shape_into(sq, shp), not a.is_empty())
		_same("shape2 count", shp.get_intersection_count(), a.size())
		for i in mini(a.size(), shp.get_intersection_count()):
			_same("shape2 rid", shp.get_collider_rid(i), a[i].rid)
			_same("shape2 id", shp.get_collider_id(i), a[i].collider_id)
			_same("shape2 collider", shp.get_collider(i), a[i].collider)
			_same("shape2 shape", shp.get_collider_shape(i), a[i].shape)
		var cm: PackedFloat32Array = space.cast_motion(sq)
		var cm_hit: bool = space.cast_motion_into(sq, cast)
		_same("cast2 hit", cm_hit, cm.size() == 2 and cm[0] < 1.0)
		if cm.size() == 2:
			_same("cast2 safe", cast.safe_fraction, cm[0])
			_same("cast2 unsafe", cast.unsafe_fraction, cm[1])
		col.max_collisions = max_n
		var cp: Array = space.collide_shape(sq, max_n)
		_same("collide2 any", space.collide_shape_into(sq, col), not cp.is_empty())
		_same("collide2 count", col.get_collision_count() * 2, cp.size())
		for i in mini(cp.size() / 2, col.get_collision_count()):
			_same("collide2 on query", col.get_point_on_queried_shape(i), cp[i * 2])
			_same("collide2 on other", col.get_point_on_colliding_shape(i), cp[i * 2 + 1])
		var ri: Dictionary = space.get_rest_info(sq)
		var r_hit: bool = space.get_rest_info_into(sq, rest)
		_same("rest2 hit", r_hit, not ri.is_empty())
		if r_hit and not ri.is_empty():
			_same("rest2 point", rest.point, ri.point)
			_same("rest2 normal", rest.normal, ri.normal)
			_same("rest2 rid", rest.collider_rid, ri.rid)
			_same("rest2 id", rest.collider_id, ri.collider_id)
			_same("rest2 shape", rest.collider_shape, ri.shape)
			_same("rest2 velocity", rest.collider_velocity, ri.linear_velocity)
		var pq := PhysicsPointQueryParameters2D.new()
		pq.position = _rv2(220)
		pnt.max_intersections = max_n
		var pa: Array = space.intersect_point(pq, max_n)
		_same("point2 any", space.intersect_point_into(pq, pnt), not pa.is_empty())
		_same("point2 count", pnt.get_intersection_count(), pa.size())
		for i in mini(pa.size(), pnt.get_intersection_count()):
			_same("point2 rid", pnt.get_collider_rid(i), pa[i].rid)
			_same("point2 id", pnt.get_collider_id(i), pa[i].collider_id)
			_same("point2 shape", pnt.get_collider_shape(i), pa[i].shape)
