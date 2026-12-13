extends ColorRect

signal resume_requested
signal save_requested(leave: bool)
signal title_requested
signal controls_requested

const Art = preload("res://ui/hud_art.gd")

var needs_overwrite := false
var _leaving := false


func _ready() -> void:
	%Resume.icon = Art.icon(Art.Icon.PLAY)
	%Save.icon = Art.icon(Art.Icon.SCROLL)
	%Controls.icon = Art.icon(Art.Icon.BOOK)
	%Title.icon = Art.icon(Art.Icon.PINE)
	%Resume.pressed.connect(resume_requested.emit)
	%Save.pressed.connect(_save)
	%Controls.pressed.connect(controls_requested.emit)
	%Title.pressed.connect(_confirm.bind(true))
	%Confirm.pressed.connect(func() -> void: save_requested.emit(_leaving))
	%Discard.pressed.connect(title_requested.emit)
	%Back.pressed.connect(open)


func open() -> void:
	show()
	$Center.show()
	%Heading.text = "World paused"
	%Message.hide()
	_actions([%Resume, %Save, %Controls, %Title])
	%Resume.grab_focus()


func _actions(buttons: Array) -> void:
	# Keep focus inside the dialog, including when using Tab.
	for child in %Resume.get_parent().get_children():
		if child is Button:
			child.visible = child in buttons
	for index in buttons.size():
		var button: Button = buttons[index]
		button.focus_previous = button.get_path_to(buttons[index - 1])
		button.focus_next = button.get_path_to(buttons[(index + 1) % buttons.size()])
		button.focus_neighbor_top = button.focus_previous
		button.focus_neighbor_bottom = button.focus_next
		button.focus_neighbor_left = button.get_path_to(button)
		button.focus_neighbor_right = button.get_path_to(button)


func back() -> void:
	if %Back.visible:
		open()
	else:
		resume_requested.emit()


func _save() -> void:
	if needs_overwrite:
		_confirm(false)
	else:
		save_requested.emit(false)


func _confirm(leave: bool) -> void:
	_leaving = leave
	%Message.remove_theme_color_override("font_color")
	%Heading.text = "Return to main menu?" if leave else "Replace saved world?"
	%Confirm.text = "Save and return" if leave else "Replace save"
	%Message.text = "Saving replaces the world in Continue." if needs_overwrite else "Save your progress before leaving?"
	%Message.show()
	_actions([%Confirm, %Discard, %Back] if leave else [%Confirm, %Back])
	%Back.grab_focus()


func saved(success: bool) -> void:
	open()
	if success:
		needs_overwrite = false
	%Message.text = "Game saved" if success else "Save failed. Check free space and try again."
	%Message.add_theme_color_override("font_color", Color("8ae7ab") if success else Color("ff927b"))
	%Message.show()


func show_controls(showing: bool) -> void:
	$Center.visible = not showing
	if not showing:
		if %Back.visible:
			%Back.grab_focus()
		else:
			%Controls.grab_focus()
