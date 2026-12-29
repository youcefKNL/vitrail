-- Pour les essais : clique sur l'élément de Vitrail dont le nom lu par VoiceOver finit par le texte donné.
on run argv
	set vus to ""
	tell application "System Events" to tell process "Vitrail"
		repeat with x in (entire contents of window 1)
			set t to ""
			repeat with a in {"AXDescription", "AXTitle", "AXValue"}
				try
					set v to value of attribute (contents of a) of x
					if v is not missing value then set t to t & "|" & (v as text)
				end try
			end repeat
			set vus to vus & (role of x) & t & linefeed
			if (role of x) is in {"AXCheckBox", "AXButton"} and t contains (item 1 of argv) then
				perform action "AXPress" of x
				return "clic " & (item 1 of argv)
			end if
		end repeat
	end tell
	error "introuvable : " & (item 1 of argv) & linefeed & vus
end run
