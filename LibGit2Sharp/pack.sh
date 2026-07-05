#!/bin/bash

rm -rf ../local-feed/*.*

dotnet build -c Release
dotnet pack -c Release -p:MinVerSkip=true -p:Version=1.2.3-local -o ../local-feed
