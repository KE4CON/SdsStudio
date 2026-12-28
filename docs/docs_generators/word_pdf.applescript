-- Print guide .docx files to PDF with Microsoft Word for Mac. The macOS twin of word_pdf.ps1.
-- Called by make_pdf.py; usage:  osascript word_pdf.applescript a.docx [b.docx ...]   (full paths)
--
-- Word opens each file, fills in the Contents page (the TOC field python-docx leaves without page
-- numbers), saves <name>.pdf beside it, and closes WITHOUT saving: the .docx is never changed. The same
-- PDF-only touches as on Windows:
--   * the "Contents" heading is not listed inside its own table of contents;
--   * level-2 entries (sections) are indented under their chapter.
-- Prints "PDF: <path>" per file written; ends with an error if any file failed.
-- The first run may make macOS ask whether the terminal may control Microsoft Word: click Allow/OK.

property tocBookmark : "PdfTocBody"
property maxFieldsToScan : 50

on run argv
	set report to {}
	set failures to 0
	set wasRunning to application "Microsoft Word" is running
	repeat with docxPath in argv
		set docxPath to docxPath as text
		try
			set end of report to my printOne(docxPath)
		on error message number code
			set failures to failures + 1
			set end of report to "  PDF FAILED for " & docxPath & ": " & message & " (" & code & ")"
		end try
	end repeat
	-- Leave Word as we found it: only quit it if this script started it and nothing else was opened since.
	if not wasRunning then
		tell application "Microsoft Word"
			if (count of documents) is 0 then quit saving no
		end tell
	end if
	set AppleScript's text item delimiters to linefeed
	set summary to report as text
	if failures > 0 then error summary number 1
	return summary
end run

on printOne(docxPath)
	set pdfPath to (text 1 thru -6 of docxPath) & ".pdf"
	set docName to do shell script "basename " & quoted form of docxPath
	with timeout of 900 seconds
		tell application "Microsoft Word"
			if (exists document docName) then error docName & " is already open in Word. Close it first."
			open file name docxPath add to recent files false
			set d to document docName
			try
				set paragraph format left indent of paragraph format of Word style "TOC 2" of d to 14 -- points
				-- Keep the "Contents" heading out of its own list: bookmark everything after the TOC and add the \b
				-- switch, so the field only collects headings inside that bookmark.
				set fieldCount to count of fields of d
				if fieldCount > maxFieldsToScan then set fieldCount to maxFieldsToScan
				repeat with i from 1 to fieldCount
					set f to field i of d
					if field type of f is field toc then
						set bodyStart to end of content of result range of f
						set bodyEnd to end of content of text object of d
						make new bookmark at d with properties {name:tocBookmark, start of bookmark:bodyStart, end of bookmark:bodyEnd}
						set codeText to content of field code of f
						if codeText does not contain "\\b " then set content of field code of f to codeText & " \\b " & tocBookmark & " "
						exit repeat
					end if
				end repeat
				if (count of tables of contents of d) is 0 then error "no Contents page found"
				set t to table of contents 1 of d
				update t
				-- Twice, so page numbers settle after the Contents page itself takes up room.
				repeat 2 times
					repaginate d
					update page numbers t
				end repeat
				set pageCount to compute statistics d statistic statistic pages
				save as d file name pdfPath file format format PDF
				close d saving no
			on error message number code
				try
					close document docName saving no
				end try
				error message number code
			end try
		end tell
	end timeout
	return "  PDF:      " & pdfPath & "  (" & pageCount & " pages, Word)"
end printOne
