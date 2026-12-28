@echo off
pushd "%~dp0"
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /r:System.Security.dll /r:System.Web.Extensions.dll /out:"..\CodexAccounts.exe" Accounts.cs
set "result=%errorlevel%"
popd
exit /b %result%
