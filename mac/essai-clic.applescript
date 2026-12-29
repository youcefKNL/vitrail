-- Pour les essais : clique sur l'élément de Vitrail dont le nom lu par VoiceOver contient le texte donné.
-- Avec un second texte : l'écrit dans ce champ, puis Entrée.
on run argv
	set vus to ""
	tell application "System Events" to tell process "Vitrail"
		set frontmost to true
		set tout to entire contents of window 1
		repeat with i from 1 to count of tout
			set x to item i of tout
			set r to "?"
			set t to ""
			repeat with a in {"AXRole", "AXDescription", "AXTitle", "AXValue"}
				try
					set v to value of attribute (contents of a) of x
					if (contents of a) is "AXRole" then set r to v as text
					if v is not missing value then set t to t & "|" & (v as text)
				end try
			end repeat
			set vus to vus & t & linefeed
			if t contains (item 1 of argv) and r is in {"AXCheckBox", "AXButton", "AXTextField"} then
				if (count of argv) > 1 then
					set focused of x to true
					keystroke (item 2 of argv)
					key code 36
				else
					perform action "AXPress" of x
				end if
				return "clic " & (item 1 of argv)
			end if
		end repeat
	end tell
	error "introuvable : " & (item 1 of argv) & linefeed & vus
end run
