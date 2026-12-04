extends Node3D
# BoneAttachment3D bind and unbind: an attachment connects its skeleton's skeleton_updated when it enters the tree
# (_check_bind) and disconnects it when it leaves (_check_unbind). Both build callable_mp(this, &on_skeleton_update),
# and disconnect finds the connection by the callable's hash. A release template built with GCC full LTO on stock 4.7.2
# hashed the callable differently at the two sites (CallableCustomMethodPointerBase::_setup read the typed Data
# fields as uint32_t words, a strict-aliasing violation), so the unbind missed: "Attempt to disconnect a nonexistent
# connection" and the connection stayed on the skeleton.
# Four cases, ROUNDS times each: remove attachments one by one; a branch leaves the tree; a skeleton built off the tree
# enters it; an attachment re-parented to another skeleton. Prints one line per case with the connection counts, then
# BONEHASH with the totals, and quits with 0 when every count is right and no disconnect error was logged, else 1.
const ROUNDS := 50

class Counter extends Logger:
	var mutex := Mutex.new()
	var n := 0
	func _log_error(_function, _file, _line, code, rationale, _notify, _type, _bt):
		if ("nonexistent connection" in rationale) or ("nonexistent connection" in code):
			mutex.lock()
			n += 1
			mutex.unlock()
	func _log_message(_message, _error):
		pass

var counter := Counter.new()
var wrong := 0
var checks := 0

func skel(bones: int) -> Skeleton3D:
	var sk := Skeleton3D.new()
	for i in bones:
		sk.add_bone("b%d" % i)
		if i > 0:
			sk.set_bone_parent(i, i - 1)
	return sk

func att(sk: Skeleton3D, bone: int) -> BoneAttachment3D:
	var a := BoneAttachment3D.new()
	a.bone_name = "b%d" % bone
	sk.add_child(a)
	return a

func conns(sk: Skeleton3D) -> int:
	return sk.get_signal_connection_list("skeleton_updated").size()

func expect(got: int, want: int) -> String:
	checks += 1
	if got != want:
		wrong += 1
	return "%d/%d" % [got, want]

func _ready():
	OS.add_logger(counter)
	var cases := {"remove": "", "branch": "", "offtree": "", "reparent": ""}
	for r in ROUNDS:
		# 1: four attachments on a skeleton in the tree, removed one by one
		var sk := skel(4)
		add_child(sk)
		var atts := []
		for i in 4:
			atts.append(att(sk, i))
		var line := expect(conns(sk), 4)
		for i in 4:
			sk.remove_child(atts[i])
			line += " " + expect(conns(sk), 3 - i)
			atts[i].free()
		if r == 0: cases["remove"] = line
		sk.free()
		# 2: a branch (skeleton + 3 attachments) leaves the tree
		sk = skel(3)
		add_child(sk)
		for i in 3:
			att(sk, i)
		line = expect(conns(sk), 3)
		remove_child(sk)
		line += " " + expect(conns(sk), 0)
		if r == 0: cases["branch"] = line
		sk.free()
		# 3: a skeleton built off the tree with 3 attachments enters the tree, then leaves it
		sk = skel(3)
		for i in 3:
			att(sk, i)
		line = expect(conns(sk), 0)
		add_child(sk)
		line += " " + expect(conns(sk), 3)
		remove_child(sk)
		line += " " + expect(conns(sk), 0)
		if r == 0: cases["offtree"] = line
		sk.free()
		# 4: an attachment re-parented from one skeleton to another, both in the tree
		var a := skel(2)
		var b := skel(2)
		add_child(a)
		add_child(b)
		var at := att(a, 1)
		a.remove_child(at)
		b.add_child(at)
		line = expect(conns(a), 0) + " " + expect(conns(b), 1)
		remove_child(b)
		line += " " + expect(conns(b), 0)
		if r == 0: cases["reparent"] = line
		a.free()
		b.free()
	for k in cases:
		print("case %s (got/want, round 1): %s" % [k, cases[k]])
	var ok := wrong == 0 and counter.n == 0
	print("BONEHASH rounds=%d checks=%d wrong_counts=%d disconnect_errors=%d %s" % [ROUNDS, checks, wrong, counter.n, "ok" if ok else "FAILED"])
	OS.remove_logger(counter)
	get_tree().quit(0 if ok else 1)
